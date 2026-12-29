namespace AssetOps.Api.Features.Assets;

public class Asset
{
    public Guid Id { get; set; }
    public required string AssetCode { get; set; }

    // Database sinh giá trị này. Nó nằm trong QR nên client không được tự đặt.
    public Guid PublicId { get; private set; }

    public required string Name { get; set; }
    public required Guid DeviceTypeId { get; set; }
    public string? Manufacturer { get; set; }
    public string? Model { get; set; }
    public string? SerialNumber { get; set; }
    public DateOnly? PurchaseDate { get; set; }
    public decimal? PurchasePrice { get; set; }
    public DateOnly? WarrantyUntil { get; set; }
    public required Guid BranchId { get; set; }
    public Guid? RoomId { get; set; }
    public AssetLifecycleStatus LifecycleStatus { get; set; } = AssetLifecycleStatus.Active;
    public AssetCondition Condition { get; set; } = AssetCondition.Operational;
    public CustodyState CustodyState { get; set; } = CustodyState.Available;

    // Mọi nghiệp vụ phải gán lại, nếu không EF Core có thể không sinh UPDATE và Version không được kiểm tra.
    public required DateTimeOffset UpdatedAt { get; set; }

    public uint Version { get; private set; }
}
