namespace AssetOps.Api.Features.Catalog;

public class DeviceType
{
    public Guid Id { get; set; }
    public required string Code { get; set; }
    public required string Name { get; set; }

    // Trống nghĩa là chưa ai xác nhận loại này có phải kiểm định hay không.
    public DateTimeOffset? InspectionReviewedAt { get; set; }
    public Guid? InspectionReviewedBy { get; set; }
}
