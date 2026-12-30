using System.Security.Claims;
using System.Text.Json;
using AssetOps.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace AssetOps.Api.Features.Assets;

public static class AssetHistory
{
    public static readonly string PurchasePriceField = FieldName(nameof(Asset.PurchasePrice));

    // Do hệ thống tự sinh, không phải thay đổi của người dùng.
    private static readonly HashSet<string> SystemProperties =
        [nameof(Asset.Id), nameof(Asset.PublicId), nameof(Asset.UpdatedAt), nameof(Asset.Version)];

    private sealed record FieldChange(object? Before, object? After);

    // Thêm sự kiện vào cùng DbContext, để nó được lưu trong cùng lần SaveChanges với thay đổi.
    // Trả false khi không có gì đổi; lúc đó không được lưu, để version giữ nguyên.
    public static bool TrackChanges(
        this AppDbContext db, Asset asset, AssetEventType type, ClaimsPrincipal user, DateTimeOffset now)
    {
        var entry = db.Entry(asset);
        var isNew = entry.State == EntityState.Added;
        var changes = entry.Properties
            .Where(p => !SystemProperties.Contains(p.Metadata.Name))
            .Where(p => isNew ? p.CurrentValue is not null : p.IsModified)
            .ToDictionary(
                p => FieldName(p.Metadata.Name),
                p => new FieldChange(isNew ? null : p.OriginalValue, p.CurrentValue));
        if (changes.Count == 0)
        {
            return false;
        }

        asset.UpdatedAt = now;
        db.AssetEvents.Add(new AssetEvent
        {
            AssetId = asset.Id,
            Type = type,
            ActorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!),
            OccurredAt = now,
            Changes = JsonSerializer.SerializeToElement(changes, JsonSerializerOptions.Web),
        });
        return true;
    }

    private static string FieldName(string propertyName) => JsonNamingPolicy.CamelCase.ConvertName(propertyName);
}
