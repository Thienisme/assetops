using AssetOps.Api.Features.Assets;
using AssetOps.Api.Features.Auth;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AssetOps.Api.Data.Configurations;

public class AssetEventConfiguration : IEntityTypeConfiguration<AssetEvent>
{
    public void Configure(EntityTypeBuilder<AssetEvent> builder)
    {
        builder.ToTable("asset_events", table => table.HasCheckConstraint(
            "ck_asset_events_type",
            "type IN ('Created', 'Updated', 'Relocated')"));

        builder.Property(e => e.Type).HasConversion<string>();
        builder.HasIndex(e => new { e.AssetId, e.OccurredAt }).IsDescending(false, true);

        builder.HasOne<Asset>().WithMany().HasForeignKey(e => e.AssetId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany()
            .HasForeignKey(e => e.ActorId)
            .HasConstraintName("fk_asset_events_users_actor_id")
            .OnDelete(DeleteBehavior.Restrict);
    }
}
