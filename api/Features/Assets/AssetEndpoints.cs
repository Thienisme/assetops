using System.Security.Claims;
using AssetOps.Api.Data;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace AssetOps.Api.Features.Assets;

public record AssetResponse(Guid Id, string AssetCode, string Name, Guid BranchId);

public record AssetListResponse(IReadOnlyList<AssetResponse> Items, int Total);

public static class AssetEndpoints
{
    public static void MapAssets(this IEndpointRouteBuilder app)
    {
        app.MapGet("/assets", ListAsync);
        app.MapGet("/assets/{id:guid}", GetAsync);
    }

    private static async Task<Ok<AssetListResponse>> ListAsync(
        ClaimsPrincipal user, AppDbContext db, CancellationToken cancellationToken)
    {
        // Đếm và lấy danh sách từ cùng một truy vấn đã lọc, để tổng số không lộ thiết bị của cơ sở khác.
        var visible = db.Assets.VisibleTo(user);
        var total = await visible.CountAsync(cancellationToken);
        var items = await visible
            .OrderBy(a => a.AssetCode)
            .Select(a => new AssetResponse(a.Id, a.AssetCode, a.Name, a.BranchId))
            .ToListAsync(cancellationToken);
        return TypedResults.Ok(new AssetListResponse(items, total));
    }

    // Ngoài phạm vi và không tồn tại đi chung một nhánh, nên người gọi không phân biệt được hai trường hợp.
    private static async Task<Results<Ok<AssetResponse>, NotFound>> GetAsync(
        Guid id, ClaimsPrincipal user, AppDbContext db, CancellationToken cancellationToken)
    {
        var asset = await db.Assets
            .VisibleTo(user)
            .Where(a => a.Id == id)
            .Select(a => new AssetResponse(a.Id, a.AssetCode, a.Name, a.BranchId))
            .SingleOrDefaultAsync(cancellationToken);
        return asset is null ? TypedResults.NotFound() : TypedResults.Ok(asset);
    }
}
