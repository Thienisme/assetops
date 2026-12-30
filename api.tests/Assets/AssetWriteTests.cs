using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using AssetOps.Api.Data;
using AssetOps.Api.Features.Assets;
using AssetOps.Api.Features.Auth;
using AssetOps.Api.Features.Catalog;
using AssetOps.Api.Tests.Data;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace AssetOps.Api.Tests.Assets;

[Collection(DatabaseCollection.Name)]
public class AssetWriteTests(DatabaseFixture database) : IAsyncLifetime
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
    [InlineData(true)]
    [InlineData(false)]
    public async Task A1_ManagerCreates_AssetAlwaysBelongsToOwnBranch(bool sendsAnotherBranch)
    {
        var (manager, client) = await LoggedInAsync(UserRole.Manager);
        var body = await NewAssetAsync();
        body["branchId"] = sendsAnotherBranch ? (await _db.AddBranchAsync()).Id : null;
        body["assetCode"] = $"  {((string)body["assetCode"]!).ToLowerInvariant()} ";

        var response = await client.PostAsJsonAsync("/assets", body);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.Content.ReadFromJsonAsync<JsonElement>();
        var asset = await ReadAssetAsync(created.GetProperty("id").GetGuid());
        Assert.Equal($"/assets/{asset.Id}", response.Headers.Location?.OriginalString);
        Assert.Equal(manager.BranchId, asset.BranchId);
        Assert.Equal(asset.AssetCode.Trim().ToUpperInvariant(), asset.AssetCode);
        Assert.NotEqual(Guid.Empty, asset.PublicId);
        Assert.Equal(
            (AssetLifecycleStatus.Active, AssetCondition.Operational, CustodyState.Available),
            (asset.LifecycleStatus, asset.Condition, asset.CustodyState));
        Assert.Equal(asset.Version, created.GetProperty("version").GetUInt32());
    }

    [Fact]
    public async Task A1_AdminCreates_MustChooseBranch()
    {
        var (_, client) = await LoggedInAsync(UserRole.Admin);
        var branch = await _db.AddBranchAsync();
        var room = await _db.AddRoomAsync(branch);
        var body = await NewAssetAsync();
        body["roomId"] = room.Id;

        var withoutBranch = await client.PostAsJsonAsync("/assets", body);
        body["branchId"] = branch.Id;
        var withBranch = await client.PostAsJsonAsync("/assets", body);

        await AssertInvalidAsync(withoutBranch, "branchId");
        Assert.Equal(HttpStatusCode.Created, withBranch.StatusCode);
        var created = await withBranch.Content.ReadFromJsonAsync<JsonElement>();
        var asset = await ReadAssetAsync(created.GetProperty("id").GetGuid());
        Assert.Equal((branch.Id, (Guid?)room.Id), (asset.BranchId, asset.RoomId));
    }

    [Theory]
    [InlineData(UserRole.Employee)]
    [InlineData(UserRole.Technician)]
    public async Task A2_EmployeeAndTechnician_CannotWrite(UserRole role)
    {
        var (user, client) = await LoggedInAsync(role);
        var branch = user.BranchId is null ? await _db.AddBranchAsync() : await BranchOfAsync(user);
        var room = await _db.AddRoomAsync(branch);
        var asset = await _db.AddAssetAsync(branch);
        var newAsset = await NewAssetAsync();
        newAsset["branchId"] = branch.Id;
        var edit = EditOf(asset);
        edit["name"] = "Tên mới";

        var responses = new[]
        {
            await client.PostAsJsonAsync("/assets", newAsset),
            await client.PutAsJsonAsync($"/assets/{asset.Id}", edit),
            await client.PostAsJsonAsync($"/assets/{asset.Id}/relocate", new { roomId = room.Id }),
        };

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode));
        await AssertUntouchedAsync(asset);
        var code = (string)newAsset["assetCode"]!;
        Assert.False(await _db.Assets.AnyAsync(a => a.AssetCode == code));
    }

    [Fact]
    public async Task A3_EachChange_WritesOneEventWithOnlyChangedFields()
    {
        var (manager, client) = await LoggedInAsync(UserRole.Manager);
        var branch = await BranchOfAsync(manager);
        var firstRoom = await _db.AddRoomAsync(branch);
        var secondRoom = await _db.AddRoomAsync(branch);
        var body = await NewAssetAsync();
        body["roomId"] = firstRoom.Id;
        body["purchasePrice"] = 1000.50m;

        var created = await (await client.PostAsJsonAsync("/assets", body)).Content.ReadFromJsonAsync<JsonElement>();
        var id = created.GetProperty("id").GetGuid();
        var creation = Assert.Single(await EventsOfAsync(id));

        var edit = EditOf(await ReadAssetAsync(id));
        edit["name"] = "Máy siêu âm";
        edit["purchaseDate"] = "2026-05-01";
        edit["purchasePrice"] = null;
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync($"/assets/{id}", edit)).StatusCode);
        var update = Assert.Single(await EventsOfAsync(id), e => e.Id != creation.Id);

        var relocated = await client.PostAsJsonAsync($"/assets/{id}/relocate", new { roomId = secondRoom.Id });
        Assert.Equal(HttpStatusCode.OK, relocated.StatusCode);
        var events = await EventsOfAsync(id);
        var relocation = Assert.Single(events, e => e.Id != creation.Id && e.Id != update.Id);

        Assert.Equal(AssetEventType.Created, creation.Type);
        Assert.Equal((null, "Máy điện tim"), Change(creation, "name"));
        Assert.Equal((null, branch.Id.ToString()), Change(creation, "branchId"));
        Assert.False(creation.Changes.TryGetProperty("serialNumber", out _));

        Assert.Equal(AssetEventType.Updated, update.Type);
        Assert.Equal(["name", "purchaseDate", "purchasePrice"], FieldsOf(update));
        Assert.Equal(("Máy điện tim", "Máy siêu âm"), Change(update, "name"));
        Assert.Equal((null, "2026-05-01"), Change(update, "purchaseDate"));
        Assert.Equal(("1000.50", null), Change(update, "purchasePrice"));

        Assert.Equal(AssetEventType.Relocated, relocation.Type);
        Assert.Equal(["roomId"], FieldsOf(relocation));
        Assert.Equal((firstRoom.Id.ToString(), secondRoom.Id.ToString()), Change(relocation, "roomId"));

        Assert.All(events, e => Assert.Equal(manager.Id, e.ActorId));
        Assert.Equal((await ReadAssetAsync(id)).UpdatedAt, relocation.OccurredAt);
    }

    [Fact]
    public async Task A3_EventCannotBeSaved_AssetIsNotChangedEither()
    {
        var beforeSave = new BeforeSaveInterceptor();
        var factory = WithInterceptor(beforeSave);
        var manager = await _db.AddUserWithPasswordAsync(Password, UserRole.Manager);
        var client = await factory.CreateLoggedInClientAsync(manager.UserName!, Password);
        var asset = await _db.AddAssetAsync(await BranchOfAsync(manager));
        // Người thực hiện không tồn tại, nên khóa ngoại từ chối sự kiện. Nếu thiết bị và sự kiện được lưu
        // thành hai lần thì lần đầu vẫn thành công, và thiết bị đổi mà không có lịch sử.
        beforeSave.Action = context =>
        {
            foreach (var assetEvent in context.ChangeTracker.Entries<AssetEvent>())
            {
                assetEvent.Entity.ActorId = Guid.NewGuid();
            }

            return Task.CompletedTask;
        };
        var edit = EditOf(asset);
        edit["name"] = "Tên mới";

        var response = await client.PutAsJsonAsync($"/assets/{asset.Id}", edit);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        await AssertUntouchedAsync(asset);
    }

    [Fact]
    public async Task A4_NothingChanged_WritesNothing()
    {
        var (manager, client) = await LoggedInAsync(UserRole.Manager);
        var branch = await BranchOfAsync(manager);
        var room = await _db.AddRoomAsync(branch);
        var asset = await _db.AddAssetAsync(branch, room, configure: a => a.PurchasePrice = 10m);
        var edit = EditOf(asset);
        // Khoảng trắng thừa và cách viết số khác nhau không phải là thay đổi.
        edit["name"] = $" {asset.Name} ";
        edit["assetCode"] = asset.AssetCode.ToLowerInvariant();
        edit["serialNumber"] = "  ";
        edit["purchasePrice"] = 10.00m;

        var update = await client.PutAsJsonAsync($"/assets/{asset.Id}", edit);
        var relocate = await client.PostAsJsonAsync($"/assets/{asset.Id}/relocate", new { roomId = room.Id });

        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        Assert.Equal(HttpStatusCode.OK, relocate.StatusCode);
        await AssertUntouchedAsync(asset);
    }

    // API phải so với version client đã đọc. Nếu so với version vừa đọc lại từ database thì luôn khớp,
    // và người lưu sau ghi đè người lưu trước mà không ai biết.
    [Theory]
    [InlineData("Tên của người thứ hai")]
    [InlineData("Tên của người thứ nhất")]
    public async Task A5_VersionReadBeforeSomeoneElseSaved_Returns409(string nameSentBySecond)
    {
        var (manager, first) = await LoggedInAsync(UserRole.Manager);
        var second = await _factory.CreateLoggedInClientAsync(manager.UserName!, Password);
        var asset = await _db.AddAssetAsync(await BranchOfAsync(manager));
        var url = $"/assets/{asset.Id}";
        var readByFirst = await first.GetFromJsonAsync<JsonElement>(url);
        var readBySecond = await second.GetFromJsonAsync<JsonElement>(url);

        var firstEdit = EditOf(asset, readByFirst.GetProperty("version").GetUInt32());
        firstEdit["name"] = "Tên của người thứ nhất";
        var firstSave = await first.PutAsJsonAsync(url, firstEdit);
        var secondEdit = EditOf(asset, readBySecond.GetProperty("version").GetUInt32());
        secondEdit["name"] = nameSentBySecond;
        var secondSave = await second.PutAsJsonAsync(url, secondEdit);

        Assert.Equal(HttpStatusCode.OK, firstSave.StatusCode);
        await AssertProblemAsync(secondSave, HttpStatusCode.Conflict, "CONCURRENT_UPDATE");
        Assert.Equal("Tên của người thứ nhất", (await ReadAssetAsync(asset.Id)).Name);
        Assert.Single(await EventsOfAsync(asset.Id));

        // Đọc lại rồi lưu thì được, và version mới nằm ngay trong câu trả lời của lần lưu.
        secondEdit["name"] = "Tên sau khi đọc lại";
        secondEdit["version"] = (await firstSave.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("version").GetUInt32();
        Assert.Equal(HttpStatusCode.OK, (await second.PutAsJsonAsync(url, secondEdit)).StatusCode);
    }

    // Ép đúng thứ tự: request đã đọc và kiểm tra xong, người khác lưu, rồi request mới lưu.
    [Theory]
    [InlineData("update")]
    [InlineData("relocate")]
    public async Task A6_SomeoneSavesBetweenReadAndSave_Returns409(string operation)
    {
        var beforeSave = new BeforeSaveInterceptor();
        var factory = WithInterceptor(beforeSave);
        var manager = await _db.AddUserWithPasswordAsync(Password, UserRole.Manager);
        var client = await factory.CreateLoggedInClientAsync(manager.UserName!, Password);
        var branch = await BranchOfAsync(manager);
        var room = await _db.AddRoomAsync(branch);
        var asset = await _db.AddAssetAsync(branch);
        beforeSave.Action = async _ =>
        {
            beforeSave.Action = null;
            await using var other = database.CreateContext();
            var sameAsset = await other.Assets.SingleAsync(a => a.Id == asset.Id);
            sameAsset.Model = "Người khác vừa sửa";
            sameAsset.UpdatedAt = DateTimeOffset.UtcNow;
            await other.SaveChangesAsync();
        };

        var edit = EditOf(asset);
        edit["name"] = "Tên mới";
        var response = operation == "update"
            ? await client.PutAsJsonAsync($"/assets/{asset.Id}", edit)
            : await client.PostAsJsonAsync($"/assets/{asset.Id}/relocate", new { roomId = room.Id });

        await AssertProblemAsync(response, HttpStatusCode.Conflict, "CONCURRENT_UPDATE");
        var saved = await ReadAssetAsync(asset.Id);
        Assert.Equal(("Người khác vừa sửa", asset.Name, null), (saved.Model, saved.Name, saved.RoomId));
        Assert.Empty(await EventsOfAsync(asset.Id));
    }

    [Fact]
    public async Task A7_DuplicateCode_Returns409AndLeavesNoEvent()
    {
        var (manager, client) = await LoggedInAsync(UserRole.Manager);
        var taken = await _db.AddAssetAsync(await _db.AddBranchAsync());
        var asset = await _db.AddAssetAsync(await BranchOfAsync(manager));
        var body = await NewAssetAsync();
        body["assetCode"] = taken.AssetCode.ToLowerInvariant();
        var edit = EditOf(asset);
        edit["assetCode"] = taken.AssetCode.ToLowerInvariant();
        var eventsBefore = await _db.AssetEvents.CountAsync();

        var create = await client.PostAsJsonAsync("/assets", body);
        var update = await client.PutAsJsonAsync($"/assets/{asset.Id}", edit);

        await AssertProblemAsync(create, HttpStatusCode.Conflict, "ASSET_CODE_TAKEN");
        await AssertProblemAsync(update, HttpStatusCode.Conflict, "ASSET_CODE_TAKEN");
        await AssertUntouchedAsync(asset);
        Assert.Equal(eventsBefore, await _db.AssetEvents.CountAsync());
    }

    [Fact]
    public async Task A8_Update_IgnoresBranchRoomAndStates()
    {
        var (manager, client) = await LoggedInAsync(UserRole.Manager);
        var branch = await BranchOfAsync(manager);
        var room = await _db.AddRoomAsync(branch);
        var otherRoom = await _db.AddRoomAsync(await _db.AddBranchAsync());
        var asset = await _db.AddAssetAsync(branch, room);
        var edit = EditOf(asset);
        edit["name"] = "Tên mới";
        edit["branchId"] = otherRoom.BranchId;
        edit["roomId"] = otherRoom.Id;
        edit["lifecycleStatus"] = "Disposed";
        edit["condition"] = "OutOfService";
        edit["custodyState"] = "Assigned";
        edit["publicId"] = Guid.NewGuid();

        var response = await client.PutAsJsonAsync($"/assets/{asset.Id}", edit);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var saved = await ReadAssetAsync(asset.Id);
        Assert.Equal("Tên mới", saved.Name);
        Assert.Equal(
            (branch.Id, (Guid?)room.Id, asset.PublicId, asset.LifecycleStatus, asset.Condition, asset.CustodyState),
            (saved.BranchId, saved.RoomId, saved.PublicId, saved.LifecycleStatus, saved.Condition, saved.CustodyState));
        Assert.Equal(["name"], FieldsOf(Assert.Single(await EventsOfAsync(asset.Id))));
    }

    [Fact]
    public async Task A9_RoomOfAnotherBranch_LooksExactlyLikeMissingRoom()
    {
        var (manager, client) = await LoggedInAsync(UserRole.Manager);
        var branch = await BranchOfAsync(manager);
        var asset = await _db.AddAssetAsync(branch);
        var otherRoom = await _db.AddRoomAsync(await _db.AddBranchAsync());
        var closedRoom = await _db.AddRoomAsync(branch);
        await _db.Rooms.Where(r => r.Id == closedRoom.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.IsActive, false));
        var url = $"/assets/{asset.Id}/relocate";

        var missing = await AssertInvalidAsync(await client.PostAsJsonAsync(url, new { roomId = Guid.NewGuid() }), "roomId");
        var other = await AssertInvalidAsync(await client.PostAsJsonAsync(url, new { roomId = otherRoom.Id }), "roomId");
        await AssertInvalidAsync(await client.PostAsJsonAsync(url, new { roomId = closedRoom.Id }), "roomId");
        await AssertInvalidAsync(await client.PostAsJsonAsync(url, new { }), "roomId");
        var body = await NewAssetAsync();
        body["roomId"] = otherRoom.Id;
        await AssertInvalidAsync(await client.PostAsJsonAsync("/assets", body), "roomId");

        Assert.Equal(missing, other);
        await AssertUntouchedAsync(asset);
    }

    [Theory]
    [InlineData("lifecycle_status = 'Disposed'", HttpStatusCode.Conflict, HttpStatusCode.Conflict)]
    [InlineData("custody_state = 'InTransfer'", HttpStatusCode.OK, HttpStatusCode.Conflict)]
    [InlineData("custody_state = 'Assigned'", HttpStatusCode.OK, HttpStatusCode.OK)]
    public async Task A10_DisposedAndInTransferAssets_AreProtected(
        string state, HttpStatusCode expectedUpdate, HttpStatusCode expectedRelocate)
    {
        var (manager, client) = await LoggedInAsync(UserRole.Manager);
        var branch = await BranchOfAsync(manager);
        var room = await _db.AddRoomAsync(branch);
        var asset = await _db.AddAssetAsync(branch);
        var sql = "UPDATE assets SET " + state + " WHERE id = {0}";
        await _db.Database.ExecuteSqlRawAsync(sql, asset.Id);
        var edit = EditOf(await ReadAssetAsync(asset.Id));
        edit["name"] = "Tên mới";

        var update = await client.PutAsJsonAsync($"/assets/{asset.Id}", edit);
        var relocate = await client.PostAsJsonAsync($"/assets/{asset.Id}/relocate", new { roomId = room.Id });

        await AssertStatusAsync(update, expectedUpdate);
        await AssertStatusAsync(relocate, expectedRelocate);
        var saved = await ReadAssetAsync(asset.Id);
        Assert.Equal(expectedUpdate == HttpStatusCode.OK ? "Tên mới" : asset.Name, saved.Name);
        Assert.Equal(expectedRelocate == HttpStatusCode.OK ? room.Id : null, saved.RoomId);

        static async Task AssertStatusAsync(HttpResponseMessage response, HttpStatusCode expected)
        {
            if (expected == HttpStatusCode.Conflict)
            {
                await AssertProblemAsync(response, expected, "INVALID_TRANSITION");
            }

            Assert.Equal(expected, response.StatusCode);
        }
    }

    [Fact]
    public async Task A14_AssetOfAnotherBranch_IsNotFoundEverywhere()
    {
        var (manager, client) = await LoggedInAsync(UserRole.Manager);
        var ownRoom = await _db.AddRoomAsync(await BranchOfAsync(manager));
        var otherBranch = await _db.AddBranchAsync();
        var asset = await _db.AddAssetAsync(otherBranch);
        var edit = EditOf(asset);
        edit["name"] = "Tên mới";

        async Task<HttpResponseMessage[]> CallAllAsync(Guid id) =>
        [
            await client.GetAsync($"/assets/{id}"),
            await client.GetAsync($"/assets/{id}/events"),
            await client.PutAsJsonAsync($"/assets/{id}", edit),
            await client.PostAsJsonAsync($"/assets/{id}/relocate", new { roomId = ownRoom.Id }),
        ];

        foreach (var (outOfScope, missing) in (await CallAllAsync(asset.Id)).Zip(await CallAllAsync(Guid.NewGuid())))
        {
            Assert.Equal(HttpStatusCode.NotFound, outOfScope.StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
            Assert.Equal(await ReadWithoutTraceIdAsync(missing), await ReadWithoutTraceIdAsync(outOfScope));
        }

        await AssertUntouchedAsync(asset);
    }

    public static TheoryData<string, object?> InvalidFields => new()
    {
        { "assetCode", null },
        { "assetCode", "ECG 01" },
        { "assetCode", "MÁY-01" },
        { "assetCode", new string('A', 51) },
        { "name", "   " },
        { "name", new string('a', 201) },
        { "serialNumber", new string('a', 201) },
        { "deviceTypeId", null },
        { "deviceTypeId", "11111111-1111-1111-1111-111111111111" },
        { "purchasePrice", -1m },
        { "purchasePrice", 1.234m },
        { "purchasePrice", 100_000_000_000_000_000m },
    };

    [Theory]
    [MemberData(nameof(InvalidFields))]
    public async Task A15_InvalidField_Returns400NamingTheField(string field, object? value)
    {
        var (manager, client) = await LoggedInAsync(UserRole.Manager);
        var asset = await _db.AddAssetAsync(await BranchOfAsync(manager));
        var body = await NewAssetAsync();
        body[field] = value;
        var edit = EditOf(asset);
        edit[field] = value;

        var create = await client.PostAsJsonAsync("/assets", body);
        var update = await client.PutAsJsonAsync($"/assets/{asset.Id}", edit);

        await AssertInvalidAsync(create, field);
        await AssertInvalidAsync(update, field);
        await AssertUntouchedAsync(asset);
    }

    [Fact]
    public async Task A15_UpdateWithoutVersionOrWithBrokenJson_Returns400()
    {
        var (manager, client) = await LoggedInAsync(UserRole.Manager);
        var asset = await _db.AddAssetAsync(await BranchOfAsync(manager));
        var edit = EditOf(asset);
        edit.Remove("version");

        var withoutVersion = await client.PutAsJsonAsync($"/assets/{asset.Id}", edit);
        var brokenJson = await client.PutAsync(
            $"/assets/{asset.Id}", new StringContent("{ \"name\": ", System.Text.Encoding.UTF8, "application/json"));

        await AssertInvalidAsync(withoutVersion, "version");
        Assert.Equal(HttpStatusCode.BadRequest, brokenJson.StatusCode);
    }

    private async Task<(User User, HttpClient Client)> LoggedInAsync(UserRole role)
    {
        var user = await _db.AddUserWithPasswordAsync(Password, role);
        return (user, await _factory.CreateLoggedInClientAsync(user.UserName!, Password));
    }

    private WebApplicationFactory<Program> WithInterceptor(BeforeSaveInterceptor interceptor) =>
        _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.ConfigureDbContext<AppDbContext>(options => options.AddInterceptors(interceptor))));

    private Task<Branch> BranchOfAsync(User user) => _db.Branches.SingleAsync(b => b.Id == user.BranchId);

    private Task<Asset> ReadAssetAsync(Guid id) => _db.Assets.AsNoTracking().SingleAsync(a => a.Id == id);

    private Task<List<AssetEvent>> EventsOfAsync(Guid assetId) =>
        _db.AssetEvents.AsNoTracking().Where(e => e.AssetId == assetId).ToListAsync();

    private async Task<Dictionary<string, object?>> NewAssetAsync() => new()
    {
        ["assetCode"] = TestData.UniqueCode("NEW"),
        ["name"] = "Máy điện tim",
        ["deviceTypeId"] = (await _db.AddDeviceTypeAsync()).Id,
    };

    private static Dictionary<string, object?> EditOf(Asset asset, uint? version = null) => new()
    {
        ["version"] = version ?? asset.Version,
        ["assetCode"] = asset.AssetCode,
        ["name"] = asset.Name,
        ["deviceTypeId"] = asset.DeviceTypeId,
        ["manufacturer"] = asset.Manufacturer,
        ["model"] = asset.Model,
        ["serialNumber"] = asset.SerialNumber,
        ["purchaseDate"] = asset.PurchaseDate,
        ["purchasePrice"] = asset.PurchasePrice,
        ["warrantyUntil"] = asset.WarrantyUntil,
    };

    private async Task AssertUntouchedAsync(Asset asset)
    {
        Assert.Equal(asset.Version, (await ReadAssetAsync(asset.Id)).Version);
        Assert.Empty(await EventsOfAsync(asset.Id));
    }

    private static string[] FieldsOf(AssetEvent e) => [.. e.Changes.EnumerateObject().Select(p => p.Name).Order()];

    private static (string? Before, string? After) Change(AssetEvent e, string field)
    {
        var change = e.Changes.GetProperty(field);
        return (Text(change.GetProperty("before")), Text(change.GetProperty("after")));

        static string? Text(JsonElement value) => value.ValueKind == JsonValueKind.Null ? null : value.ToString();
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(code, problem.GetProperty("code").GetString());
        Assert.False(string.IsNullOrEmpty(problem.GetProperty("detail").GetString()));
    }

    private static async Task<string> AssertInvalidAsync(HttpResponseMessage response, string field)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await ReadWithoutTraceIdAsync(response);
        var errors = JsonNode.Parse(body)!["errors"]!.AsObject();
        Assert.Equal([field], errors.Select(e => e.Key));
        return body;
    }

    private static async Task<string> ReadWithoutTraceIdAsync(HttpResponseMessage response)
    {
        var problem = (await response.Content.ReadFromJsonAsync<JsonObject>())!;
        problem.Remove("traceId");
        return problem.ToJsonString();
    }

    private sealed class BeforeSaveInterceptor : SaveChangesInterceptor
    {
        public Func<DbContext, Task>? Action { get; set; }

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (Action is { } action)
            {
                await action(eventData.Context!);
            }

            return result;
        }
    }
}
