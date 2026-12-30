using System.Text.RegularExpressions;

namespace AssetOps.Api.Features.Assets;

// Thông tin mô tả, dùng chung cho tạo và sửa. Các cột trạng thái không có ở đây nên client gửi lên cũng bị bỏ qua.
public abstract partial record AssetDetails
{
    public string? AssetCode { get; init => field = TextInput.Clean(value)?.ToUpperInvariant(); }
    public string? Name { get; init => field = TextInput.Clean(value); }
    public Guid? DeviceTypeId { get; init; }
    public string? Manufacturer { get; init => field = TextInput.Clean(value); }
    public string? Model { get; init => field = TextInput.Clean(value); }
    public string? SerialNumber { get; init => field = TextInput.Clean(value); }
    public DateOnly? PurchaseDate { get; init; }
    public decimal? PurchasePrice { get; init; }
    public DateOnly? WarrantyUntil { get; init; }

    public Dictionary<string, string> Validate()
    {
        var errors = new Dictionary<string, string>();
        if (AssetCode is null)
        {
            errors["assetCode"] = "Chưa nhập mã thiết bị.";
        }
        else if (AssetCode.Length > 50 || !AssetCodeFormat().IsMatch(AssetCode))
        {
            errors["assetCode"] = "Mã thiết bị tối đa 50 ký tự, chỉ gồm chữ không dấu, số và . _ / - nằm giữa, ví dụ ECG-01.";
        }

        if (Name is null)
        {
            errors["name"] = "Chưa nhập tên thiết bị.";
        }

        foreach (var (field, value) in new[]
        {
            ("name", Name), ("manufacturer", Manufacturer), ("model", Model), ("serialNumber", SerialNumber),
        })
        {
            if (value?.Length > 200)
            {
                errors[field] = "Tối đa 200 ký tự.";
            }
        }

        if (DeviceTypeId is null)
        {
            errors["deviceTypeId"] = "Chưa chọn loại thiết bị.";
        }

        // Cột là numeric(18,2): quá hai chữ số lẻ thì database tự làm tròn, quá lớn thì báo lỗi.
        if (PurchasePrice is { } price && (price is < 0 or >= 10_000_000_000_000_000m || decimal.Round(price, 2) != price))
        {
            errors["purchasePrice"] = "Giá mua không được âm và có tối đa hai chữ số lẻ.";
        }

        return errors;
    }

    public void ApplyTo(Asset asset)
    {
        asset.AssetCode = AssetCode!;
        asset.Name = Name!;
        asset.DeviceTypeId = DeviceTypeId!.Value;
        asset.Manufacturer = Manufacturer;
        asset.Model = Model;
        asset.SerialNumber = SerialNumber;
        asset.PurchaseDate = PurchaseDate;
        asset.PurchasePrice = PurchasePrice;
        asset.WarrantyUntil = WarrantyUntil;
    }

    // Phải khớp với ck_assets_asset_code_format trong database.
    [GeneratedRegex(@"^[A-Z0-9]+([._/-][A-Z0-9]+)*\z")]
    private static partial Regex AssetCodeFormat();
}

public record CreateAssetRequest : AssetDetails
{
    // Chỉ có tác dụng với Admin. Cơ sở của Manager lấy từ database.
    public Guid? BranchId { get; init; }
    public Guid? RoomId { get; init; }
}

public record UpdateAssetRequest : AssetDetails
{
    public uint? Version { get; init; }
}

public record RelocateAssetRequest(Guid? RoomId);
