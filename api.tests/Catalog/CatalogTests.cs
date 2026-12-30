using System.Net.Http.Json;
using System.Text.Json;
using AssetOps.Api.Data;
using AssetOps.Api.Features.Auth;
using AssetOps.Api.Tests.Data;
using Microsoft.EntityFrameworkCore;

namespace AssetOps.Api.Tests.Catalog;

[Collection(DatabaseCollection.Name)]
public class CatalogTests(DatabaseFixture database) : IAsyncLifetime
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
    [InlineData(UserRole.Technician, true)]
    [InlineData(UserRole.Manager, false)]
    [InlineData(UserRole.Employee, false)]
    public async Task D1_EveryoneSeesBranchesAndDeviceTypes_ButRoomsFollowBranchScope(UserRole role, bool seesOtherRooms)
    {
        var user = await _db.AddUserWithPasswordAsync(Password, role);
        var client = await _factory.CreateLoggedInClientAsync(user.UserName!, Password);
        var ownBranch = user.BranchId is null
            ? await _db.AddBranchAsync()
            : await _db.Branches.SingleAsync(b => b.Id == user.BranchId);
        var ownRoom = await _db.AddRoomAsync(ownBranch);
        var otherRoom = await _db.AddRoomAsync(await _db.AddBranchAsync());
        var deviceType = await _db.AddDeviceTypeAsync();

        var branches = await IdsAsync(client, "/branches");
        var rooms = await IdsAsync(client, "/rooms");
        var roomsOfOtherBranch = await IdsAsync(client, $"/rooms?branchId={otherRoom.BranchId}");
        var deviceTypes = await IdsAsync(client, "/device-types");

        Assert.Contains(ownBranch.Id, branches);
        Assert.Contains(otherRoom.BranchId, branches);
        Assert.Contains(ownRoom.Id, rooms);
        Assert.Equal(seesOtherRooms, rooms.Contains(otherRoom.Id));
        Assert.Equal(seesOtherRooms ? [otherRoom.Id] : [], roomsOfOtherBranch);
        Assert.Contains(deviceType.Id, deviceTypes);
    }

    private static async Task<Guid[]> IdsAsync(HttpClient client, string url)
    {
        var items = await client.GetFromJsonAsync<JsonElement>(url);
        return [.. items.EnumerateArray().Select(i => i.GetProperty("id").GetGuid())];
    }
}
