using System.Text.Json;
using AssetOps.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace AssetOps.Api.Features.Assets;

public record NamedReference(Guid Id, string Code, string Name);

public record AssetResponse(
    Guid Id,
    Guid PublicId,
    string AssetCode,
    string Name,
    NamedReference DeviceType,
    string? Manufacturer,
    string? Model,
    string? SerialNumber,
    DateOnly? PurchaseDate,
    decimal? PurchasePrice,
    DateOnly? WarrantyUntil,
    NamedReference Branch,
    NamedReference? Room,
    AssetLifecycleStatus LifecycleStatus,
    AssetCondition Condition,
    CustodyState CustodyState,
    DateTimeOffset UpdatedAt,
    uint Version);

public record AssetListResponse(IReadOnlyList<AssetResponse> Items, int Total);

public record AssetEventResponse(
    Guid Id,
    AssetEventType Type,
    DateTimeOffset OccurredAt,
    string ActorName,
    string? Reason,
    IReadOnlyDictionary<string, JsonElement> Changes);

public record AssetEventListResponse(IReadOnlyList<AssetEventResponse> Items, int Total);

public static class AssetProjection
{
    // Giá mua được bỏ ngay trong câu SQL, nên không endpoint nào dùng hàm này có thể vô tình trả nó ra.
    public static IQueryable<AssetResponse> ToResponse(
        this IQueryable<Asset> assets, AppDbContext db, bool showPurchasePrice) =>
        from a in assets
        join deviceType in db.DeviceTypes on a.DeviceTypeId equals deviceType.Id
        join branch in db.Branches on a.BranchId equals branch.Id
        from room in db.Rooms.Where(r => r.Id == a.RoomId).DefaultIfEmpty()
        select new AssetResponse(
            a.Id,
            a.PublicId,
            a.AssetCode,
            a.Name,
            new NamedReference(deviceType.Id, deviceType.Code, deviceType.Name),
            a.Manufacturer,
            a.Model,
            a.SerialNumber,
            a.PurchaseDate,
            showPurchasePrice ? a.PurchasePrice : null,
            a.WarrantyUntil,
            new NamedReference(branch.Id, branch.Code, branch.Name),
            room == null ? null : new NamedReference(room.Id, room.Code, room.Name),
            a.LifecycleStatus,
            a.Condition,
            a.CustodyState,
            a.UpdatedAt,
            a.Version);
}
