using System.Net;
using System.Net.Http.Json;
using AssetOps.Api.Features.Auth;
using AssetOps.Api.Tests.Data;
using Microsoft.EntityFrameworkCore;

namespace AssetOps.Api.Tests;

[Collection(DatabaseCollection.Name)]
public class StartupTests(DatabaseFixture database)
{
    private const string DemoPassword = "Demo-Password-1";
    private const string AdminPassword = "Admin-Password-1";

    [Fact]
    public async Task L10_StartingTwice_MigratesAndSeedsOnce()
    {
        var connectionString = database.NewDatabaseConnectionString();
        await using var db = DatabaseFixture.CreateContext(connectionString);

        await StartAsync(connectionString);
        var first = await CountAsync(db);
        await StartAsync(connectionString);

        Assert.Equal(first, await CountAsync(db));
        Assert.Equal(2, first.Branches);
        Assert.True(first.Rooms >= 4);
        var users = await db.Users.AsNoTracking().ToListAsync();
        Assert.Equal(
            [UserRole.Admin, UserRole.Employee, UserRole.Employee, UserRole.Manager, UserRole.Manager, UserRole.Technician],
            users.Select(u => u.Role).OrderBy(r => r.ToString()));
        Assert.Equal(2, users.Where(u => u.Role == UserRole.Manager).Select(u => u.BranchId).Distinct().Count());
        // Mật khẩu demo công khai: nếu bị khóa tạm được thì ai cũng khóa được tài khoản demo.
        Assert.All(users, u => Assert.Equal(u.Role == UserRole.Admin, u.LockoutEnabled));
    }

    // Bản đã deploy có tài khoản từ trước, nên loại thiết bị không được phụ thuộc vào bước tạo tài khoản.
    [Fact]
    public async Task D2_DatabaseWithUsersButNoDeviceTypes_GetsThemOnce()
    {
        var connectionString = database.NewDatabaseConnectionString();
        await using var db = DatabaseFixture.CreateContext(connectionString);
        await StartAsync(connectionString);
        await db.DeviceTypes.ExecuteDeleteAsync();

        await StartAsync(connectionString);
        var first = await db.DeviceTypes.AsNoTracking().ToListAsync();
        await StartAsync(connectionString);

        Assert.NotEmpty(first);
        Assert.Equal(first.Count, await db.DeviceTypes.CountAsync());
        // Chưa ai rà soát thì không được coi là "không cần kiểm định".
        Assert.All(first, d => Assert.Null(d.InspectionReviewedAt));
    }

    [Fact]
    public async Task L10_SeededUsers_LogInOnlyWithTheirOwnPassword()
    {
        var connectionString = database.NewDatabaseConnectionString();
        await using var factory = CreateFactory(connectionString, DemoPassword, AdminPassword);
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("Origin", ApiFactory.WebOrigin);
        await using var db = DatabaseFixture.CreateContext(connectionString);

        foreach (var user in await db.Users.AsNoTracking().ToListAsync())
        {
            var isAdmin = user.Role == UserRole.Admin;
            var withDemo = await client.PostAsJsonAsync("/auth/login", new { user.UserName, Password = DemoPassword });
            var withAdmin = await client.PostAsJsonAsync("/auth/login", new { user.UserName, Password = AdminPassword });

            Assert.Equal(isAdmin ? HttpStatusCode.Unauthorized : HttpStatusCode.OK, withDemo.StatusCode);
            Assert.Equal(isAdmin ? HttpStatusCode.OK : HttpStatusCode.Unauthorized, withAdmin.StatusCode);
        }
    }

    [Theory]
    [InlineData(DemoPassword, "")]
    [InlineData("", AdminPassword)]
    [InlineData(DemoPassword, DemoPassword)]
    [InlineData("weak", AdminPassword)]
    public async Task L10_UnsafeSeedPasswords_StopStartupWithoutLeavingData(string demoPassword, string adminPassword)
    {
        var connectionString = database.NewDatabaseConnectionString();
        await using var factory = CreateFactory(connectionString, demoPassword, adminPassword);

        var exception = Assert.Throws<InvalidOperationException>(() => factory.CreateClient());

        Assert.Contains("Seed:", exception.Message);
        await using var db = DatabaseFixture.CreateContext(connectionString);
        Assert.Equal(new Counts(0, 0, 0), await CountAsync(db));
    }

    [Fact]
    public async Task L10_WithoutSeedPasswords_CreatesNoData()
    {
        var connectionString = database.NewDatabaseConnectionString();
        await using var factory = CreateFactory(connectionString, "", "");

        var response = await factory.CreateClient().GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await using var db = DatabaseFixture.CreateContext(connectionString);
        Assert.Equal(new Counts(0, 0, 0), await CountAsync(db));
    }

    [Theory]
    [InlineData("ConnectionStrings:Migrations")]
    [InlineData("ConnectionStrings:Default")]
    public void L16_ProductionWithoutConnectionString_DoesNotStart(string missing)
    {
        using var factory = CreateFactory(database.ConnectionString, "", "");
        factory.Settings[missing] = "";

        var exception = Assert.Throws<InvalidOperationException>(() => factory.CreateClient());

        Assert.Contains(missing, exception.Message);
    }

    [Fact]
    public void L16_FailedMigration_DoesNotStart()
    {
        using var factory = CreateFactory(database.ConnectionString, "", "");
        factory.Settings["ConnectionStrings:Migrations"] = "Host=127.0.0.1;Port=1;Database=none;Username=none;Timeout=1";

        Assert.ThrowsAny<Exception>(() => factory.CreateClient());
    }

    private static async Task StartAsync(string connectionString)
    {
        await using var factory = CreateFactory(connectionString, DemoPassword, AdminPassword);
        factory.CreateClient();
    }

    private static ApiFactory CreateFactory(string connectionString, string demoPassword, string adminPassword) => new()
    {
        Environment = "Production",
        Settings = new()
        {
            ["ConnectionStrings:Default"] = connectionString,
            ["ConnectionStrings:Migrations"] = connectionString,
            ["Seed:DemoPassword"] = demoPassword,
            ["Seed:AdminPassword"] = adminPassword,
        },
    };

    private static async Task<Counts> CountAsync(AssetOps.Api.Data.AppDbContext db) =>
        new(await db.Branches.CountAsync(), await db.Rooms.CountAsync(), await db.Users.CountAsync());

    private sealed record Counts(int Branches, int Rooms, int Users);
}
