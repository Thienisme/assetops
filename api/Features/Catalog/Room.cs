namespace AssetOps.Api.Features.Catalog;

public class Room
{
    public Guid Id { get; set; }
    public required Guid BranchId { get; set; }
    public required string Code { get; set; }
    public required string Name { get; set; }
    public bool IsStorage { get; set; }
    public bool IsActive { get; set; } = true;
}
