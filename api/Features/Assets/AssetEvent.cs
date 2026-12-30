using System.Text.Json;
using System.Text.Json.Serialization;

namespace AssetOps.Api.Features.Assets;

// Chỉ thêm, không sửa, không xóa.
public class AssetEvent
{
    public Guid Id { get; set; }
    public required Guid AssetId { get; set; }
    public required AssetEventType Type { get; set; }
    public required Guid ActorId { get; set; }
    public required DateTimeOffset OccurredAt { get; set; }
    public string? Reason { get; set; }

    // Id của phiếu hoặc bản ghi gây ra sự kiện, ví dụ phiếu điều chuyển.
    public Guid? RefId { get; set; }

    // Dạng { "tênTrường": { "before": ..., "after": ... } }, chỉ gồm các trường đã đổi.
    public required JsonElement Changes { get; set; }
}

[JsonConverter(typeof(JsonStringEnumConverter<AssetEventType>))]
public enum AssetEventType
{
    Created,
    Updated,
    Relocated,
}
