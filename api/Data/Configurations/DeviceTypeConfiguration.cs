using AssetOps.Api.Features.Auth;
using AssetOps.Api.Features.Catalog;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AssetOps.Api.Data.Configurations;

public class DeviceTypeConfiguration : IEntityTypeConfiguration<DeviceType>
{
    public void Configure(EntityTypeBuilder<DeviceType> builder)
    {
        builder.ToTable("device_types", table => table.HasCheckConstraint(
            "ck_device_types_inspection_review",
            "(inspection_reviewed_at IS NULL) = (inspection_reviewed_by IS NULL)"));

        builder.Property(d => d.Code).HasMaxLength(50);
        builder.Property(d => d.Name).HasMaxLength(200);
        builder.HasIndex(d => d.Code).IsUnique().HasDatabaseName("ux_device_types_code");

        builder.HasOne<User>().WithMany()
            .HasForeignKey(d => d.InspectionReviewedBy)
            .HasConstraintName("fk_device_types_users_inspection_reviewed_by")
            .OnDelete(DeleteBehavior.Restrict);
    }
}
