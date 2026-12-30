using System.Security.Claims;
using AssetOps.Api.Data;
using AssetOps.Api.Features.Auth;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace AssetOps.Api.Features.Assets;

public static class AssetCommands
{
    public static async Task<Results<Created<AssetResponse>, ValidationProblem, ProblemHttpResult>> CreateAsync(
        CreateAssetRequest request,
        ClaimsPrincipal user,
        AppDbContext db,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var branchId = user.SeesAllBranches() ? request.BranchId : user.OwnBranchId();
        var errors = await ValidateAsync(request, db, cancellationToken);
        if (branchId is null)
        {
            errors["branchId"] = "Chưa chọn cơ sở.";
        }
        else if (!await db.Branches.AnyAsync(b => b.Id == branchId && b.IsActive, cancellationToken))
        {
            errors["branchId"] = "Cơ sở không tồn tại hoặc đã ngừng hoạt động.";
        }
        else if (request.RoomId is { } roomId && !await IsUsableRoomAsync(db, roomId, branchId.Value, cancellationToken))
        {
            errors["roomId"] = InvalidRoom;
        }

        if (errors.Count > 0)
        {
            return Problems.Invalid(errors);
        }

        var now = clock.GetUtcNow();
        var asset = new Asset
        {
            AssetCode = request.AssetCode!,
            Name = request.Name!,
            DeviceTypeId = request.DeviceTypeId!.Value,
            BranchId = branchId!.Value,
            RoomId = request.RoomId,
            UpdatedAt = now,
        };
        request.ApplyTo(asset);
        db.Assets.Add(asset);
        db.TrackChanges(asset, AssetEventType.Created, user, now);

        return await TrySaveAsync(db, cancellationToken) is { } conflict
            ? conflict
            : TypedResults.Created($"/assets/{asset.Id}", await ReadAsync(asset.Id, user, db, cancellationToken));
    }

    public static async Task<Results<Ok<AssetResponse>, NotFound, ValidationProblem, ProblemHttpResult>> UpdateAsync(
        Guid id,
        UpdateAssetRequest request,
        ClaimsPrincipal user,
        AppDbContext db,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var asset = await db.Assets.VisibleTo(user).SingleOrDefaultAsync(a => a.Id == id, cancellationToken);
        if (asset is null)
        {
            return TypedResults.NotFound();
        }

        if (request.Version is null)
        {
            return Problems.Invalid("version", "Thiếu version đã đọc.");
        }

        // xmin chỉ chặn được thay đổi xen giữa lần đọc ở trên và SaveChanges. Người dùng mở form từ trước đó,
        // nên phải tự so với version họ đã đọc.
        if (asset.Version != request.Version)
        {
            return ConcurrentUpdate();
        }

        if (asset.LifecycleStatus == AssetLifecycleStatus.Disposed)
        {
            return Problems.Conflict("INVALID_TRANSITION", "Thiết bị đã thanh lý nên không sửa được.");
        }

        var errors = await ValidateAsync(request, db, cancellationToken);
        if (errors.Count > 0)
        {
            return Problems.Invalid(errors);
        }

        request.ApplyTo(asset);
        if (db.TrackChanges(asset, AssetEventType.Updated, user, clock.GetUtcNow())
            && await TrySaveAsync(db, cancellationToken) is { } conflict)
        {
            return conflict;
        }

        return TypedResults.Ok(await ReadAsync(id, user, db, cancellationToken));
    }

    public static async Task<Results<Ok<AssetResponse>, NotFound, ValidationProblem, ProblemHttpResult>> RelocateAsync(
        Guid id,
        RelocateAssetRequest request,
        ClaimsPrincipal user,
        AppDbContext db,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var asset = await db.Assets.VisibleTo(user).SingleOrDefaultAsync(a => a.Id == id, cancellationToken);
        if (asset is null)
        {
            return TypedResults.NotFound();
        }

        if (asset.LifecycleStatus == AssetLifecycleStatus.Disposed)
        {
            return Problems.Conflict("INVALID_TRANSITION", "Thiết bị đã thanh lý nên không đổi phòng được.");
        }

        if (asset.CustodyState == CustodyState.InTransfer)
        {
            return Problems.Conflict("INVALID_TRANSITION", "Thiết bị đang điều chuyển nên không đổi phòng được.");
        }

        if (request.RoomId is not { } roomId)
        {
            return Problems.Invalid("roomId", "Chưa chọn phòng.");
        }

        if (!await IsUsableRoomAsync(db, roomId, asset.BranchId, cancellationToken))
        {
            return Problems.Invalid("roomId", InvalidRoom);
        }

        asset.RoomId = roomId;
        if (db.TrackChanges(asset, AssetEventType.Relocated, user, clock.GetUtcNow())
            && await TrySaveAsync(db, cancellationToken) is { } conflict)
        {
            return conflict;
        }

        return TypedResults.Ok(await ReadAsync(id, user, db, cancellationToken));
    }

    // Phòng của cơ sở khác và phòng không tồn tại dùng chung một câu, để không lộ phòng nào có thật.
    private const string InvalidRoom = "Phòng không tồn tại trong cơ sở này hoặc đã ngừng dùng.";

    private static Task<bool> IsUsableRoomAsync(
        AppDbContext db, Guid roomId, Guid branchId, CancellationToken cancellationToken) =>
        db.Rooms.AnyAsync(r => r.Id == roomId && r.BranchId == branchId && r.IsActive, cancellationToken);

    private static async Task<Dictionary<string, string>> ValidateAsync(
        AssetDetails details, AppDbContext db, CancellationToken cancellationToken)
    {
        var errors = details.Validate();
        if (details.DeviceTypeId is { } deviceTypeId
            && !await db.DeviceTypes.AnyAsync(d => d.Id == deviceTypeId, cancellationToken))
        {
            errors["deviceTypeId"] = "Loại thiết bị không tồn tại.";
        }

        return errors;
    }

    private static async Task<ProblemHttpResult?> TrySaveAsync(AppDbContext db, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return null;
        }
        catch (DbUpdateConcurrencyException)
        {
            return ConcurrentUpdate();
        }
        // Không kiểm tra trùng mã trước khi lưu: hai request cùng lúc đều sẽ thấy "chưa có". Để database quyết định.
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: "ux_assets_asset_code",
        })
        {
            return Problems.Conflict("ASSET_CODE_TAKEN", "Mã thiết bị này đã được dùng. Hãy chọn mã khác.");
        }
    }

    private static ProblemHttpResult ConcurrentUpdate() => Problems.Conflict(
        "CONCURRENT_UPDATE", "Thiết bị vừa được người khác thay đổi. Hãy tải lại rồi thử lại.");

    private static Task<AssetResponse> ReadAsync(
        Guid id, ClaimsPrincipal user, AppDbContext db, CancellationToken cancellationToken) =>
        db.Assets.VisibleTo(user)
            .Where(a => a.Id == id)
            .ToResponse(db, user.SeesPurchasePrice())
            .SingleAsync(cancellationToken);
}
