using AssetOps.Api.Features.Catalog;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AssetOps.Api.Data.Configurations;

public class RoomConfiguration : IEntityTypeConfiguration<Room>
{
    public void Configure(EntityTypeBuilder<Room> builder)
    {
        builder.ToTable("rooms");
        builder.Property(r => r.Code).HasMaxLength(50);
        builder.Property(r => r.Name).HasMaxLength(200);
        builder.HasIndex(r => new { r.BranchId, r.Code }).IsUnique().HasDatabaseName("ux_rooms_branch_id_code");

        // Khóa ngoại kép từ assets cần một unique constraint trên đúng cặp cột này.
        builder.HasAlternateKey(r => new { r.Id, r.BranchId }).HasName("ak_rooms_id_branch_id");

        builder.HasOne<Branch>().WithMany().HasForeignKey(r => r.BranchId).OnDelete(DeleteBehavior.Restrict);
    }
}
