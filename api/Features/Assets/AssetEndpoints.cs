using System.Security.Claims;
using AssetOps.Api.Data;
using AssetOps.Api.Features.Auth;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace AssetOps.Api.Features.Assets;

public record AssetFilter(
    string? Search,
    Guid? BranchId,
    Guid? RoomId,
    Guid? DeviceTypeId,
    AssetLifecycleStatus? LifecycleStatus,
    AssetCondition? Condition,
    CustodyState? CustodyState);

public static class AssetEndpoints
{
    public static void MapAssets(this IEndpointRouteBuilder app)
    {
        app.MapGet("/assets", ListAsync);
        app.MapGet("/assets/{id:guid}", GetAsync);
        app.MapGet("/assets/{id:guid}/events", ListEventsAsync);

        var writes = app.MapGroup("/assets")
            .RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.Admin), nameof(UserRole.Manager)));
        writes.MapPost("", AssetCommands.CreateAsync);
        writes.MapPut("/{id:guid}", AssetCommands.UpdateAsync);
        writes.MapPost("/{id:guid}/relocate", AssetCommands.RelocateAsync);
    }

    private static async Task<Results<Ok<AssetListResponse>, ValidationProblem>> ListAsync(
        [AsParameters] AssetFilter filter,
        [AsParameters] PageQuery page,
        ClaimsPrincipal user,
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        var errors = page.Validate();
        if (errors.Count > 0)
        {
            return Problems.Invalid(errors);
        }

        // Đếm và lấy danh sách từ cùng một truy vấn đã lọc, để tổng số không lộ thiết bị của cơ sở khác.
        var assets = Apply(filter, db.Assets.VisibleTo(user));
        var total = await assets.CountAsync(cancellationToken);
        var items = await assets
            .OrderBy(a => a.AssetCode)
            .Skip(page.Skip)
            .Take(page.Take)
            .ToResponse(db, user.SeesPurchasePrice())
            .ToListAsync(cancellationToken);
        return TypedResults.Ok(new AssetListResponse(items, total));
    }

    private static IQueryable<Asset> Apply(AssetFilter filter, IQueryable<Asset> assets)
    {
        if (TextInput.Clean(filter.Search) is { } search)
        {
            // Contains ở đây thành strpos chứ không phải LIKE, nên % và _ là chữ thường. Không tự ghép LIKE:
            // unaccent đổi "％" thành "%" sau khi đã thoát ký tự, và "%" đó sẽ thành ký tự đại diện.
            assets = assets.Where(a =>
                EF.Functions.Unaccent(a.AssetCode).ToLower().Contains(EF.Functions.Unaccent(search).ToLower())
                || EF.Functions.Unaccent(a.Name).ToLower().Contains(EF.Functions.Unaccent(search).ToLower())
                || EF.Functions.Unaccent(a.SerialNumber!).ToLower().Contains(EF.Functions.Unaccent(search).ToLower()));
        }

        if (filter.BranchId is { } branchId)
        {
            assets = assets.Where(a => a.BranchId == branchId);
        }

        if (filter.RoomId is { } roomId)
        {
            assets = assets.Where(a => a.RoomId == roomId);
        }

        if (filter.DeviceTypeId is { } deviceTypeId)
        {
            assets = assets.Where(a => a.DeviceTypeId == deviceTypeId);
        }

        if (filter.LifecycleStatus is { } lifecycleStatus)
        {
            assets = assets.Where(a => a.LifecycleStatus == lifecycleStatus);
        }

        if (filter.Condition is { } condition)
        {
            assets = assets.Where(a => a.Condition == condition);
        }

        if (filter.CustodyState is { } custodyState)
        {
            assets = assets.Where(a => a.CustodyState == custodyState);
        }

        return assets;
    }

    // Ngoài phạm vi và không tồn tại đi chung một nhánh, nên người gọi không phân biệt được hai trường hợp.
    private static async Task<Results<Ok<AssetResponse>, NotFound>> GetAsync(
        Guid id, ClaimsPrincipal user, AppDbContext db, CancellationToken cancellationToken)
    {
        var asset = await db.Assets
            .VisibleTo(user)
            .Where(a => a.Id == id)
            .ToResponse(db, user.SeesPurchasePrice())
            .SingleOrDefaultAsync(cancellationToken);
        return asset is null ? TypedResults.NotFound() : TypedResults.Ok(asset);
    }

    private static async Task<Results<Ok<AssetEventListResponse>, NotFound, ValidationProblem>> ListEventsAsync(
        Guid id,
        [AsParameters] PageQuery page,
        ClaimsPrincipal user,
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        if (!await db.Assets.VisibleTo(user).AnyAsync(a => a.Id == id, cancellationToken))
        {
            return TypedResults.NotFound();
        }

        var errors = page.Validate();
        if (errors.Count > 0)
        {
            return Problems.Invalid(errors);
        }

        var events = db.AssetEvents.Where(e => e.AssetId == id);
        var total = await events.CountAsync(cancellationToken);
        var rows = await events
            .Join(db.Users, e => e.ActorId, u => u.Id, (e, u) => new { Event = e, ActorName = u.FullName })
            .OrderByDescending(r => r.Event.OccurredAt)
            .ThenByDescending(r => r.Event.Id)
            .Skip(page.Skip)
            .Take(page.Take)
            .AsNoTracking()
            .ToListAsync(cancellationToken);

        var showPurchasePrice = user.SeesPurchasePrice();
        var items = rows.Select(r => new AssetEventResponse(
            r.Event.Id,
            r.Event.Type,
            r.Event.OccurredAt,
            r.ActorName,
            r.Event.Reason,
            r.Event.Changes.EnumerateObject()
                .Where(c => showPurchasePrice || c.Name != AssetHistory.PurchasePriceField)
                .ToDictionary(c => c.Name, c => c.Value)));
        return TypedResults.Ok(new AssetEventListResponse([.. items], total));
    }
}
