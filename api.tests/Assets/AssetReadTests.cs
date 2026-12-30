using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AssetOps.Api.Data;
using AssetOps.Api.Features.Assets;
using AssetOps.Api.Features.Auth;
using AssetOps.Api.Features.Catalog;
using AssetOps.Api.Tests.Data;
using Microsoft.EntityFrameworkCore;

namespace AssetOps.Api.Tests.Assets;

[Collection(DatabaseCollection.Name)]
public class AssetReadTests(DatabaseFixture database) : IAsyncLifetime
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
    [InlineData(UserRole.Admin, true)]
    [InlineData(UserRole.Manager, true)]
    [InlineData(UserRole.Technician, false)]
    [InlineData(UserRole.Employee, false)]
    public async Task A11_PurchasePrice_IsOnlyForAdminAndManager(UserRole role, bool canSeePrice)
    {
        const string oldPrice = "7654321.25";
        const string newPrice = "8765432.75";
        var (user, client) = await LoggedInAsync(role);
        var branch = user.BranchId is null ? await _db.AddBranchAsync() : await BranchOfAsync(user);
        var asset = await _db.AddAssetAsync(branch, configure: a => a.PurchasePrice = 7654321.25m);
        var admin = await _db.AddUserWithPasswordAsync(Password, UserRole.Admin);
        var adminClient = await _factory.CreateLoggedInClientAsync(admin.UserName!, Password);
        var edit = await adminClient.PutAsJsonAsync($"/assets/{asset.Id}", new
        {
            asset.Version,
            asset.AssetCode,
            asset.Name,
            asset.DeviceTypeId,
            PurchasePrice = 8765432.75m,
        });
        Assert.Equal(HttpStatusCode.OK, edit.StatusCode);

        var list = await client.GetStringAsync($"/assets?search={asset.AssetCode}");
        var detail = await client.GetStringAsync($"/assets/{asset.Id}");
        var events = await client.GetStringAsync($"/assets/{asset.Id}/events");

        Assert.All([list, detail, events], body => Assert.Equal(canSeePrice, body.Contains(newPrice)));
        Assert.Equal(canSeePrice, events.Contains(oldPrice));
        // Sự kiện chỉ đổi giá vẫn hiện, nhưng không có trường giá.
        var item = Assert.Single(JsonDocument.Parse(events).RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal(
            canSeePrice ? ["purchasePrice"] : Array.Empty<string>(),
            item.GetProperty("changes").EnumerateObject().Select(p => p.Name));
    }

    [Theory]
    [InlineData("may dien tim", "ECG")]
    [InlineData("Máy điện tim", "ECG")]
    [InlineData("MÁY ĐIỆN TIM", "ECG")]
    [InlineData("  dien  ", "ECG")]
    [InlineData("may\0 dien", "ECG")]
    [InlineData("den mo", "LAMP")]
    [InlineData("đèn mổ", "LAMP")]
    [InlineData("bv-7", "LAMP")]
    [InlineData("100%", "BP")]
    [InlineData("%", "BP")]
    [InlineData("a_1", "BP")]
    [InlineData("_", "BP")]
    [InlineData("％", "BP")]
    [InlineData("khong co", "")]
    [InlineData("", "BP,ECG,LAMP")]
    public async Task A12_Search_IgnoresAccentsAndCaseAndTreatsWildcardsAsText(string search, string expected)
    {
        var (user, client) = await LoggedInAsync(UserRole.Employee);
        var branch = await BranchOfAsync(user);
        var suffix = Guid.NewGuid().ToString("N").ToUpperInvariant();
        await _db.AddAssetAsync(branch, assetCode: $"ECG-{suffix}", configure: a => (a.Name, a.SerialNumber) = ("Máy điện tim", "AX1"));
        await _db.AddAssetAsync(branch, assetCode: $"LAMP-{suffix}", configure: a => (a.Name, a.SerialNumber) = ("Đèn mổ", "BV-7"));
        await _db.AddAssetAsync(branch, assetCode: $"BP-{suffix}", configure: a => (a.Name, a.SerialNumber) = ("Huyết áp kế 100%", "A_1"));

        var list = await ListAsync(client, $"search={Uri.EscapeDataString(search)}");
        var byCode = await ListAsync(client, $"search=lamp-{suffix.ToLowerInvariant()}");

        Assert.Equal(expected, string.Join(',', CodesOf(list).Select(c => c.Split('-')[0])));
        Assert.Equal([$"LAMP-{suffix}"], CodesOf(byCode));
    }

    [Fact]
    public async Task A12_Filters_CombineAndStayInsideVisibleBranch()
    {
        var (user, manager) = await LoggedInAsync(UserRole.Manager);
        var (_, admin) = await LoggedInAsync(UserRole.Admin);
        var branch = await BranchOfAsync(user);
        var otherBranch = await _db.AddBranchAsync();
        var room = await _db.AddRoomAsync(branch);
        var inRoom = await _db.AddAssetAsync(branch, room);
        var broken = await _db.AddAssetAsync(branch, configure: a => a.Condition = AssetCondition.OutOfService);
        var assigned = await _db.AddAssetAsync(branch, configure: a => a.CustodyState = CustodyState.Assigned);
        var disposed = await _db.AddAssetAsync(branch, configure: a => a.LifecycleStatus = AssetLifecycleStatus.Disposed);
        var other = await _db.AddAssetAsync(otherBranch);

        async Task AssertFoundAsync(HttpClient client, string query, params Asset[] expected)
        {
            var list = await ListAsync(client, query);
            Assert.Equal(expected.Select(a => a.AssetCode).Order(), CodesOf(list).Order());
            Assert.Equal(expected.Length, list.GetProperty("total").GetInt32());
        }

        await AssertFoundAsync(manager, $"roomId={room.Id}", inRoom);
        await AssertFoundAsync(manager, $"deviceTypeId={broken.DeviceTypeId}", broken);
        await AssertFoundAsync(manager, "condition=OutOfService", broken);
        await AssertFoundAsync(manager, "custodyState=Assigned", assigned);
        await AssertFoundAsync(manager, "lifecycleStatus=Disposed", disposed);
        await AssertFoundAsync(manager, $"condition=OutOfService&roomId={room.Id}");
        await AssertFoundAsync(manager, $"branchId={otherBranch.Id}");
        await AssertFoundAsync(admin, $"branchId={otherBranch.Id}", other);
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.GetAsync("/assets?condition=Unknown")).StatusCode);
    }

    [Fact]
    public async Task A13_Paging_CoversEveryAssetOnce()
    {
        var (user, client) = await LoggedInAsync(UserRole.Employee);
        var branch = await BranchOfAsync(user);
        var expected = new List<string>();
        for (var i = 0; i < 5; i++)
        {
            expected.Add((await _db.AddAssetAsync(branch)).AssetCode);
        }

        var pages = new List<JsonElement>();
        for (var page = 1; page <= 4; page++)
        {
            pages.Add(await ListAsync(client, $"page={page}&pageSize=2"));
        }

        Assert.Equal([2, 2, 1, 0], pages.Select(p => CodesOf(p).Length));
        Assert.All(pages, p => Assert.Equal(5, p.GetProperty("total").GetInt32()));
        Assert.Equal(CodesOf(await ListAsync(client, "pageSize=100")), pages.SelectMany(CodesOf));
        Assert.Equal(expected.Order(), pages.SelectMany(CodesOf).Order());
    }

    [Theory]
    [InlineData("pageSize=101", "pageSize")]
    [InlineData("pageSize=0", "pageSize")]
    [InlineData("page=0", "page")]
    [InlineData("page=2147483647", "page")]
    public async Task A13_PageOutOfRange_Returns400(string query, string field)
    {
        var (user, client) = await LoggedInAsync(UserRole.Manager);
        var asset = await _db.AddAssetAsync(await BranchOfAsync(user));

        foreach (var path in new[] { "/assets", $"/assets/{asset.Id}/events" })
        {
            var response = await client.GetAsync($"{path}?{query}");

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.True(problem.GetProperty("errors").TryGetProperty(field, out _));
        }
    }

    [Fact]
    public async Task A16_Detail_ReturnsNamesOfRelatedRecords()
    {
        var (user, client) = await LoggedInAsync(UserRole.Manager);
        var branch = await BranchOfAsync(user);
        var room = await _db.AddRoomAsync(branch);
        var withRoom = await _db.AddAssetAsync(branch, room, configure: a =>
        {
            a.Manufacturer = "Hãng A";
            a.PurchaseDate = new DateOnly(2026, 5, 1);
        });
        var withoutRoom = await _db.AddAssetAsync(branch);

        var detail = await client.GetFromJsonAsync<JsonElement>($"/assets/{withRoom.Id}");
        var noRoom = await client.GetFromJsonAsync<JsonElement>($"/assets/{withoutRoom.Id}");

        Assert.Equal(withRoom.PublicId, detail.GetProperty("publicId").GetGuid());
        Assert.Equal(branch.Name, detail.GetProperty("branch").GetProperty("name").GetString());
        Assert.Equal(room.Code, detail.GetProperty("room").GetProperty("code").GetString());
        Assert.Equal("Máy điện tim", detail.GetProperty("deviceType").GetProperty("name").GetString());
        Assert.Equal("Hãng A", detail.GetProperty("manufacturer").GetString());
        Assert.Equal("2026-05-01", detail.GetProperty("purchaseDate").GetString());
        Assert.Equal("Available", detail.GetProperty("custodyState").GetString());
        Assert.Equal(withRoom.Version, detail.GetProperty("version").GetUInt32());
        Assert.Equal(JsonValueKind.Null, noRoom.GetProperty("room").ValueKind);
    }

    [Fact]
    public async Task A17_Events_AreNewestFirstWithActorNameAndPaging()
    {
        var (user, client) = await LoggedInAsync(UserRole.Manager);
        var asset = await _db.AddAssetAsync(await BranchOfAsync(user));
        var start = DateTimeOffset.UtcNow;
        // Thêm không theo thứ tự thời gian, để chắc chắn API tự sắp xếp.
        foreach (var minute in new[] { 2, 0, 1 })
        {
            _db.Add(new AssetEvent
            {
                AssetId = asset.Id,
                Type = AssetEventType.Updated,
                ActorId = user.Id,
                OccurredAt = start.AddMinutes(minute),
                Changes = JsonSerializer.SerializeToElement(new { model = new { before = (string?)null, after = $"{minute}" } }),
            });
            await _db.SaveChangesAsync();
        }

        var url = $"/assets/{asset.Id}/events";
        var first = await client.GetFromJsonAsync<JsonElement>($"{url}?page=1&pageSize=2");
        var second = await client.GetFromJsonAsync<JsonElement>($"{url}?page=2&pageSize=2");

        JsonElement[] items = [.. first.GetProperty("items").EnumerateArray(), .. second.GetProperty("items").EnumerateArray()];
        Assert.Equal(2, first.GetProperty("items").GetArrayLength());
        Assert.Equal(3, first.GetProperty("total").GetInt32());
        Assert.Equal(["2", "1", "0"], items.Select(e => e.GetProperty("changes").GetProperty("model").GetProperty("after").GetString()));
        Assert.All(items, e => Assert.Equal(user.FullName, e.GetProperty("actorName").GetString()));
        Assert.All(items, e => Assert.Equal("Updated", e.GetProperty("type").GetString()));
    }

    private async Task<(User User, HttpClient Client)> LoggedInAsync(UserRole role)
    {
        var user = await _db.AddUserWithPasswordAsync(Password, role);
        return (user, await _factory.CreateLoggedInClientAsync(user.UserName!, Password));
    }

    private Task<Branch> BranchOfAsync(User user) => _db.Branches.SingleAsync(b => b.Id == user.BranchId);

    private static Task<JsonElement> ListAsync(HttpClient client, string query) =>
        client.GetFromJsonAsync<JsonElement>($"/assets?{query}");

    private static string[] CodesOf(JsonElement list) =>
        [.. list.GetProperty("items").EnumerateArray().Select(a => a.GetProperty("assetCode").GetString()!)];
}
