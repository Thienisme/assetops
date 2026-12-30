using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json.Nodes;
using AssetOps.Api.Data;
using AssetOps.Api.Features.Assets;
using AssetOps.Api.Features.Auth;
using AssetOps.Api.Features.Catalog;
using AssetOps.Api.Tests.Data;
using Microsoft.EntityFrameworkCore;

namespace AssetOps.Api.Tests.Assets;

[Collection(DatabaseCollection.Name)]
public class AssetScopeTests(DatabaseFixture database) : IAsyncLifetime
{
    private const string Password = "Correct-Horse-1";

    private readonly ApiFactory _factory = new()
    {
        Settings = new() { ["ConnectionStrings:Default"] = database.ConnectionString },
    };

    private readonly AppDbContext _db = database.CreateContext();

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        await _db.DisposeAsync();
        await _factory.DisposeAsync();
    }

    [Theory]
    [InlineData(UserRole.Manager)]
    [InlineData(UserRole.Employee)]
    public async Task P1_AssetOfAnotherBranch_LooksExactlyLikeMissingAsset(UserRole role)
    {
        var (user, client) = await LoggedInAsync(role);
        var ownAsset = await _db.AddAssetAsync(await BranchOfAsync(user));
        var otherAsset = await _db.AddAssetAsync(await _db.AddBranchAsync());

        var own = await client.GetAsync($"/assets/{ownAsset.Id}");
        var outOfScope = await client.GetAsync($"/assets/{otherAsset.Id}");
        var missing = await client.GetAsync($"/assets/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.OK, own.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, outOfScope.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal(missing.Content.Headers.ContentType, outOfScope.Content.Headers.ContentType);
        Assert.Equal(await ReadProblemAsync(missing), await ReadProblemAsync(outOfScope));
    }

    [Theory]
    [InlineData(UserRole.Manager)]
    [InlineData(UserRole.Employee)]
    public async Task P4_BranchUser_ListsAndCountsOnlyOwnBranchInCodeOrder(UserRole role)
    {
        var (user, client) = await LoggedInAsync(role);
        var ownBranch = await BranchOfAsync(user);
        var code = TestData.UniqueCode("ECG");
        // Thêm ngược thứ tự để thấy được khi danh sách không sắp xếp.
        var second = await _db.AddAssetAsync(ownBranch, assetCode: $"{code}-2");
        var first = await _db.AddAssetAsync(ownBranch, assetCode: $"{code}-1");
        await _db.AddAssetAsync(await _db.AddBranchAsync());

        var list = await ListAsync(client);

        Assert.Equal([first.Id, second.Id], list.Items.Select(a => a.Id));
        Assert.Equal(2, list.Total);
    }

    [Theory]
    [InlineData(UserRole.Admin)]
    [InlineData(UserRole.Technician)]
    public async Task P5_UserWithoutBranch_SeesEveryBranch(UserRole role)
    {
        var (_, client) = await LoggedInAsync(role);
        var assetA = await _db.AddAssetAsync(await _db.AddBranchAsync());
        var assetB = await _db.AddAssetAsync(await _db.AddBranchAsync());

        var list = await ListAsync(client);
        // Danh sách phân trang, nên tìm theo mã thay vì mong cả hai nằm ở trang đầu.
        var foundA = await ListAsync(client, $"?search={assetA.AssetCode}");
        var foundB = await ListAsync(client, $"?search={assetB.AssetCode}");
        var detailA = await client.GetAsync($"/assets/{assetA.Id}");
        var detailB = await client.GetAsync($"/assets/{assetB.Id}");

        Assert.Equal([assetA.Id], foundA.Items.Select(a => a.Id));
        Assert.Equal([assetB.Id], foundB.Items.Select(a => a.Id));
        Assert.Equal(await _db.Assets.CountAsync(), list.Total);
        Assert.Equal(HttpStatusCode.OK, detailA.StatusCode);
        Assert.Equal(HttpStatusCode.OK, detailB.StatusCode);
    }

    [Fact]
    public async Task P6_MovingManagerToAnotherBranch_TakesEffectOnNextRequest()
    {
        var (user, client) = await LoggedInAsync(UserRole.Manager);
        var newBranch = await _db.AddBranchAsync();
        var oldAsset = await _db.AddAssetAsync(await BranchOfAsync(user));
        var newAsset = await _db.AddAssetAsync(newBranch);

        var before = await ListAsync(client);
        await _db.Users.Where(u => u.Id == user.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.BranchId, newBranch.Id));
        var after = await ListAsync(client);

        Assert.Equal([oldAsset.Id], before.Items.Select(a => a.Id));
        Assert.Equal([newAsset.Id], after.Items.Select(a => a.Id));
        Assert.Equal(1, after.Total);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/assets/{oldAsset.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/assets/{newAsset.Id}")).StatusCode);
    }

    // Database không cho lưu các trường hợp này, nên gọi thẳng hàm lọc với principal tự tạo.
    [Theory]
    [InlineData("Manager", false)]
    [InlineData("Employee", false)]
    [InlineData("Auditor", false)]
    [InlineData("Auditor", true)]
    [InlineData(null, true)]
    public async Task P7_MissingBranchOrUnknownRole_SeesNothing(string? role, bool hasBranch)
    {
        var branch = await _db.AddBranchAsync();
        await _db.AddAssetAsync(branch);
        var claims = new List<Claim>();
        if (role is not null)
        {
            claims.Add(new(ClaimTypes.Role, role));
        }

        if (hasBranch)
        {
            claims.Add(new(AuthSetup.BranchIdClaim, branch.Id.ToString()));
        }

        var user = new ClaimsPrincipal(new ClaimsIdentity(claims, "Test"));

        Assert.Empty(await _db.Assets.VisibleTo(user).ToListAsync());
    }

    private async Task<(User User, HttpClient Client)> LoggedInAsync(UserRole role)
    {
        var user = await _db.AddUserWithPasswordAsync(Password, role);
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("Origin", ApiFactory.WebOrigin);
        var response = await client.PostAsJsonAsync("/auth/login", new { user.UserName, Password });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (user, client);
    }

    private Task<Branch> BranchOfAsync(User user) => _db.Branches.SingleAsync(b => b.Id == user.BranchId);

    private static async Task<AssetListResponse> ListAsync(HttpClient client, string query = "")
    {
        var response = await client.GetAsync($"/assets{query}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<AssetListResponse>())!;
    }

    // traceId riêng cho từng request nên không tham gia so sánh.
    private static async Task<string> ReadProblemAsync(HttpResponseMessage response)
    {
        var problem = (await response.Content.ReadFromJsonAsync<JsonObject>())!;
        problem.Remove("traceId");
        return problem.ToJsonString();
    }
}
