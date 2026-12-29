using AssetOps.Api.Features.Assets;
using AssetOps.Api.Features.Catalog;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AssetOps.Api.Data.Configurations;

public class AssetConfiguration : IEntityTypeConfiguration<Asset>
{
    public void Configure(EntityTypeBuilder<Asset> builder)
    {
        builder.ToTable("assets", table =>
        {
            table.HasCheckConstraint(
                "ck_assets_asset_code_format",
                "asset_code ~ '^[A-Z0-9]+([._/-][A-Z0-9]+)*$'");
            table.HasCheckConstraint(
                "ck_assets_purchase_price",
                "purchase_price >= 0");
            table.HasCheckConstraint(
                "ck_assets_lifecycle_status",
                "lifecycle_status IN ('Active', 'Disposed')");
            table.HasCheckConstraint(
                "ck_assets_condition",
                "condition IN ('Operational', 'OutOfService')");
            table.HasCheckConstraint(
                "ck_assets_custody_state",
                "custody_state IN ('Available', 'Assigned', 'InTransfer')");
            table.HasCheckConstraint(
                "ck_assets_disposed_custody",
                "lifecycle_status <> 'Disposed' OR custody_state = 'Available'");
            table.HasCheckConstraint(
                "ck_assets_in_transfer_no_room",
                "custody_state <> 'InTransfer' OR room_id IS NULL");
        });

        builder.Property(a => a.AssetCode).HasMaxLength(50);
        builder.Property(a => a.PublicId).HasDefaultValueSql("gen_random_uuid()");
        builder.Property(a => a.Name).HasMaxLength(200);
        builder.Property(a => a.Manufacturer).HasMaxLength(200);
        builder.Property(a => a.Model).HasMaxLength(200);
        builder.Property(a => a.SerialNumber).HasMaxLength(200);
        builder.Property(a => a.PurchasePrice).HasPrecision(18, 2);
        builder.Property(a => a.LifecycleStatus).HasConversion<string>();
        builder.Property(a => a.Condition).HasConversion<string>();
        builder.Property(a => a.CustodyState).HasConversion<string>();

        // xmin là cột hệ thống, PostgreSQL tự đổi mỗi khi dòng được cập nhật.
        builder.Property(a => a.Version).HasColumnName("xmin").IsRowVersion();

        builder.HasIndex(a => a.AssetCode).IsUnique().HasDatabaseName("ux_assets_asset_code");
        builder.HasIndex(a => a.PublicId).IsUnique().HasDatabaseName("ux_assets_public_id");
        builder.HasIndex(a => new { a.BranchId, a.CustodyState });
        builder.HasIndex(a => a.DeviceTypeId);

        builder.HasOne<Branch>().WithMany().HasForeignKey(a => a.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<DeviceType>().WithMany().HasForeignKey(a => a.DeviceTypeId).OnDelete(DeleteBehavior.Restrict);

        // Khóa kép buộc phòng phải thuộc đúng cơ sở của asset. room_id trống thì không kiểm tra.
        builder.HasOne<Room>().WithMany()
            .HasForeignKey(a => new { a.RoomId, a.BranchId })
            .HasPrincipalKey(r => new { r.Id, r.BranchId })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
