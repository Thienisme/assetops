using Microsoft.EntityFrameworkCore;

namespace AssetOps.Api.Tests.Data;

[Collection(DatabaseCollection.Name)]
public class AssetConcurrencyTests(DatabaseFixture database)
{
    [Fact]
    public async Task Asset_StaleSave_ThrowsAndKeepsFirstChange()
    {
        Guid assetId;
        await using (var setup = database.CreateContext())
        {
            assetId = (await setup.AddAssetAsync(await setup.AddBranchAsync())).Id;
        }

        await using var first = database.CreateContext();
        await using var second = database.CreateContext();
        var assetSeenByFirst = await first.Assets.SingleAsync(a => a.Id == assetId);
        var assetSeenBySecond = await second.Assets.SingleAsync(a => a.Id == assetId);

        assetSeenByFirst.Name = "Người thứ nhất";
        assetSeenByFirst.UpdatedAt = DateTimeOffset.UtcNow;
        await first.SaveChangesAsync();

        assetSeenBySecond.Name = "Người thứ hai";
        assetSeenBySecond.UpdatedAt = DateTimeOffset.UtcNow;
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync());

        await using var check = database.CreateContext();
        Assert.Equal("Người thứ nhất", (await check.Assets.SingleAsync(a => a.Id == assetId)).Name);
    }
}
