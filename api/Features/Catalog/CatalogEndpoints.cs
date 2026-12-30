using System.Security.Claims;
using AssetOps.Api.Data;
using AssetOps.Api.Features.Auth;
using Microsoft.EntityFrameworkCore;

namespace AssetOps.Api.Features.Catalog;

public record BranchResponse(Guid Id, string Code, string Name, bool IsActive);

public record RoomResponse(Guid Id, Guid BranchId, string Code, string Name, bool IsStorage, bool IsActive);

public record DeviceTypeResponse(Guid Id, string Code, string Name);

public static class CatalogEndpoints
{
    public static void MapCatalog(this IEndpointRouteBuilder app)
    {
        // Mọi vai trò thấy tên các cơ sở, vì điều chuyển cần chọn nơi nhận.
        app.MapGet("/branches", (AppDbContext db, CancellationToken cancellationToken) => db.Branches
            .OrderBy(b => b.Code)
            .Select(b => new BranchResponse(b.Id, b.Code, b.Name, b.IsActive))
            .ToListAsync(cancellationToken));

        app.MapGet("/rooms", ListRoomsAsync);

        app.MapGet("/device-types", (AppDbContext db, CancellationToken cancellationToken) => db.DeviceTypes
            .OrderBy(d => d.Name)
            .Select(d => new DeviceTypeResponse(d.Id, d.Code, d.Name))
            .ToListAsync(cancellationToken));
    }

    private static Task<List<RoomResponse>> ListRoomsAsync(
        Guid? branchId, ClaimsPrincipal user, AppDbContext db, CancellationToken cancellationToken)
    {
        var rooms = db.Rooms.AsQueryable();
        if (!user.SeesAllBranches())
        {
            var ownBranchId = user.OwnBranchId();
            rooms = rooms.Where(r => r.BranchId == ownBranchId);
        }

        if (branchId is not null)
        {
            rooms = rooms.Where(r => r.BranchId == branchId);
        }

        return rooms
            .OrderBy(r => r.BranchId)
            .ThenBy(r => r.Code)
            .Select(r => new RoomResponse(r.Id, r.BranchId, r.Code, r.Name, r.IsStorage, r.IsActive))
            .ToListAsync(cancellationToken);
    }
}
