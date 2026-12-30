using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AssetOps.Api.Data;
using AssetOps.Api.Features.Auth;
using AssetOps.Api.Tests.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AssetOps.Api.Tests.Auth;

[Collection(DatabaseCollection.Name)]
public class AuthTests(DatabaseFixture database) : IAsyncLifetime
{
    private const string Password = "Correct-Horse-1";

    private readonly ApiFactory _factory = CreateFactory(database.ConnectionString);
    private readonly AppDbContext _db = database.CreateContext();

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        await _db.DisposeAsync();
        await _factory.DisposeAsync();
    }

    // Trình duyệt từ chối cookie __Host- nếu có Domain, thiếu Secure hoặc Path khác "/".
    [Theory]
    [InlineData("Development", "assetops")]
    [InlineData("Production", "__Host-assetops")]
    public async Task L1_Login_SetsHardenedCookieAndMeReturnsUser(string environment, string cookieName)
    {
        await using var factory = CreateFactory(database.ConnectionString, environment);
        var user = await _db.AddUserWithPasswordAsync(Password, UserRole.Manager);
        var client = CreateBrowser(factory);

        var response = await LoginAsync(client, user.UserName!, Password);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var parts = Assert.Single(response.Headers.GetValues("Set-Cookie")).Split("; ");
        Assert.StartsWith($"{cookieName}=", parts[0]);
        Assert.Equal(["httponly", "path=/", "samesite=lax", "secure"], parts[1..].Select(p => p.ToLowerInvariant()).Order());

        var me = await client.GetFromJsonAsync<JsonElement>("/me");
        Assert.Equal(user.Id, me.GetProperty("id").GetGuid());
        Assert.Equal(user.UserName, me.GetProperty("userName").GetString());
        Assert.Equal("Manager", me.GetProperty("role").GetString());
        Assert.Equal(user.BranchId, me.GetProperty("branch").GetProperty("id").GetGuid());
    }

    // Render nhận HTTPS rồi chuyển vào container bằng HTTP.
    [Fact]
    public async Task L1_BehindHttpProxy_CookieIsStillSecure()
    {
        var user = await _db.AddUserWithPasswordAsync(Password);
        var client = _factory.CreateDefaultClient(new Uri("http://localhost"));
        client.DefaultRequestHeaders.Add("Origin", ApiFactory.WebOrigin);

        var response = await LoginAsync(client, user.UserName!, Password);

        Assert.Contains("; secure", Assert.Single(response.Headers.GetValues("Set-Cookie")));
    }

    [Fact]
    public async Task L2_WrongPasswordAndUnknownUser_GetTheSame401()
    {
        var user = await _db.AddUserWithPasswordAsync(Password);
        var client = CreateBrowser(_factory);

        var wrongPassword = await LoginAsync(client, user.UserName!, "Wrong-Horse-1");
        var unknownUser = await LoginAsync(client, TestData.UniqueCode("NOBODY"), Password);
        var missingFields = await client.PostAsJsonAsync("/auth/login", new { });

        var first = await AssertProblemAsync(wrongPassword, HttpStatusCode.Unauthorized, "INVALID_CREDENTIALS");
        var second = await AssertProblemAsync(unknownUser, HttpStatusCode.Unauthorized, "INVALID_CREDENTIALS");
        await AssertProblemAsync(missingFields, HttpStatusCode.Unauthorized, "INVALID_CREDENTIALS");
        Assert.Equal(first.GetProperty("detail").GetString(), second.GetProperty("detail").GetString());
        Assert.False(wrongPassword.Headers.Contains("Set-Cookie"));
    }

    [Fact]
    public async Task L3_DisabledUser_CannotLogIn()
    {
        var user = await _db.AddUserWithPasswordAsync(Password, isActive: false);
        var client = CreateBrowser(_factory);

        var rightPassword = await LoginAsync(client, user.UserName!, Password);
        var wrongPassword = await LoginAsync(client, user.UserName!, "Wrong-Horse-1");

        await AssertProblemAsync(rightPassword, HttpStatusCode.Unauthorized, "ACCOUNT_DISABLED");
        // Chỉ người biết mật khẩu mới được biết tài khoản bị khóa.
        await AssertProblemAsync(wrongPassword, HttpStatusCode.Unauthorized, "INVALID_CREDENTIALS");
        Assert.False(rightPassword.Headers.Contains("Set-Cookie"));
    }

    [Theory]
    [InlineData("GET", "/me")]
    [InlineData("POST", "/auth/logout")]
    [InlineData("GET", "/no-such-path")]
    public async Task L4_WithoutLogin_Returns401JsonWithoutRedirect(string method, string path)
    {
        var response = await CreateBrowser(_factory).SendAsync(new HttpRequestMessage(new HttpMethod(method), path));

        await AssertProblemAsync(response, HttpStatusCode.Unauthorized);
        Assert.Null(response.Headers.Location);
    }

    [Fact]
    public void L4_OnlyListedEndpointsAllowAnonymous()
    {
        var anonymous = _factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .Where(e => e.Metadata.GetMetadata<IAllowAnonymous>() is not null)
            .Cast<RouteEndpoint>()
            .Select(e => e.RoutePattern.RawText);

        Assert.Equal(["/auth/login", "/health", "/health/ready"], anonymous.Order());
    }

    [Fact]
    public async Task L5_DisablingUser_TakesEffectOnNextRequest()
    {
        var (user, client) = await LoggedInAsync();

        await _db.Users.Where(u => u.Id == user.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.IsActive, false));

        await AssertProblemAsync(await client.GetAsync("/me"), HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task L6_ChangingRole_TakesEffectOnNextRequest()
    {
        await using var factory = CreateFactory(database.ConnectionString);
        var withAdminEndpoint = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton<IStartupFilter>(new ExtraEndpoint(endpoints => endpoints
                .MapGet("/test/admin-only", () => Results.Ok())
                .RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.Admin)))))));
        var user = await _db.AddUserWithPasswordAsync(Password, UserRole.Admin);
        var client = withAdminEndpoint.CreateClient();
        client.DefaultRequestHeaders.Add("Origin", ApiFactory.WebOrigin);
        await LoginAsync(client, user.UserName!, Password);

        var asAdmin = await client.GetAsync("/test/admin-only");
        await _db.Users.Where(u => u.Id == user.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.Role, UserRole.Technician));
        var asTechnician = await client.GetAsync("/test/admin-only");

        Assert.Equal(HttpStatusCode.OK, asAdmin.StatusCode);
        await AssertProblemAsync(asTechnician, HttpStatusCode.Forbidden);
        Assert.Null(asTechnician.Headers.Location);
    }

    // eventhub và trang GitHub Pages nằm cùng tên miền gốc, nên SameSite=Lax không chặn được chúng.
    [Theory]
    [InlineData("/auth/login", "https://sibling.example.com")]
    [InlineData("/auth/login", null)]
    [InlineData("/auth/logout", "https://sibling.example.com")]
    [InlineData("/auth/logout", null)]
    public async Task L7_WriteFromUnknownOrigin_Returns403(string path, string? origin)
    {
        var (user, client) = await LoggedInAsync();
        client.DefaultRequestHeaders.Remove("Origin");
        if (origin is not null)
        {
            client.DefaultRequestHeaders.Add("Origin", origin);
        }

        var response = await client.PostAsJsonAsync(path, new { user.UserName, Password });

        await AssertProblemAsync(response, HttpStatusCode.Forbidden, "ORIGIN_NOT_ALLOWED");
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/me")).StatusCode);
    }

    [Fact]
    public async Task L8_CookieSurvivesApiRestart()
    {
        var connectionString = database.NewDatabaseConnectionString();
        await using var db = DatabaseFixture.CreateContext(connectionString);
        await db.Database.MigrateAsync();
        var user = await db.AddUserWithPasswordAsync(Password);
        string cookie;
        await using (var before = CreateFactory(connectionString))
        {
            var login = await LoginAsync(CreateBrowser(before), user.UserName!, Password);
            cookie = login.Headers.GetValues("Set-Cookie").Single().Split(';')[0];
        }

        await using var after = CreateFactory(connectionString);
        var client = after.CreateDefaultClient(new Uri("https://localhost"));
        client.DefaultRequestHeaders.Add("Cookie", cookie);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/me")).StatusCode);
        // Máy dev còn giữ khóa trên ổ đĩa nên cookie vẫn đọc được dù khóa không vào database.
        Assert.True(await db.Database.SqlQuery<bool>(
            $"SELECT EXISTS (SELECT 1 FROM data_protection_keys) AS \"Value\"").SingleAsync());
    }

    [Theory]
    [InlineData(true, HttpStatusCode.Unauthorized)]
    [InlineData(false, HttpStatusCode.OK)]
    public async Task L9_L12_FiveWrongPasswords_LockOnlyUsersWithLockoutEnabled(
        bool lockoutEnabled, HttpStatusCode expected)
    {
        var user = await _db.AddUserWithPasswordAsync(Password, lockoutEnabled: lockoutEnabled);
        var client = CreateBrowser(_factory);
        for (var i = 0; i < 5; i++)
        {
            await LoginAsync(client, user.UserName!, "Wrong-Horse-1");
        }

        var response = await LoginAsync(client, user.UserName!, Password);

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task L9_LockExpiresAfter15Minutes_AndDoesNotEndExistingSessions()
    {
        var (user, loggedIn) = await LoggedInAsync();
        var attacker = CreateBrowser(_factory);
        for (var i = 0; i < 5; i++)
        {
            await LoginAsync(attacker, user.UserName!, "Wrong-Horse-1");
        }

        Assert.Equal(HttpStatusCode.OK, (await loggedIn.GetAsync("/me")).StatusCode);
        await _db.Entry(user).ReloadAsync();
        Assert.InRange(user.LockoutEnd!.Value - DateTimeOffset.UtcNow, TimeSpan.FromMinutes(14), TimeSpan.FromMinutes(15));

        await _db.Users.Where(u => u.Id == user.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.LockoutEnd, DateTimeOffset.UtcNow.AddSeconds(-1)));
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(attacker, user.UserName!, Password)).StatusCode);
    }

    [Fact]
    public async Task L13_ChangingPassword_InvalidatesOldCookies()
    {
        var (user, client) = await LoggedInAsync();
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<User>>();

        var result = await users.ChangePasswordAsync(
            (await users.FindByIdAsync(user.Id.ToString()))!, Password, "New-Horse-2");

        Assert.True(result.Succeeded);
        await AssertProblemAsync(await client.GetAsync("/me"), HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task L14_SessionLastsEightHours_AndSlidesWhenUsed()
    {
        var clock = new AdjustableClock();
        var factory = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton<TimeProvider>(clock)));
        var user = await _db.AddUserWithPasswordAsync(Password);
        var client = CreateBrowser(factory);
        await LoginAsync(client, user.UserName!, Password);

        clock.Offset = TimeSpan.FromHours(5);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/me")).StatusCode);
        clock.Offset = TimeSpan.FromHours(12.9);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/me")).StatusCode);
        clock.Offset = TimeSpan.FromHours(21);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/me")).StatusCode);
    }

    [Fact]
    public async Task L15_Logout_RemovesCookie()
    {
        var (_, client) = await LoggedInAsync();

        var response = await client.PostAsync("/auth/logout", content: null);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/me")).StatusCode);
    }

    // Thiếu header CORS thì trình duyệt giấu câu trả lời, và web tưởng nhầm là API không chạy.
    [Fact]
    public async Task L17_UnhandledExceptionInProduction_Returns500ProblemWithCorsAndNoDetails()
    {
        const string secret = "Password=khong-duoc-lo";
        await using var factory = CreateFactory(database.ConnectionString, "Production");
        var client = CreateBrowser(factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton<IStartupFilter>(new ExtraEndpoint(endpoints => endpoints
                .MapGet("/test/throw", IResult () => throw new InvalidOperationException(secret)))))));
        var user = await _db.AddUserWithPasswordAsync(Password);
        await LoginAsync(client, user.UserName!, Password);

        var response = await client.GetAsync("/test/throw");

        await AssertProblemAsync(response, HttpStatusCode.InternalServerError);
        Assert.Equal([ApiFactory.WebOrigin], response.Headers.GetValues("Access-Control-Allow-Origin"));
        Assert.Equal(["true"], response.Headers.GetValues("Access-Control-Allow-Credentials"));
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain(secret, body);
        Assert.DoesNotContain(nameof(InvalidOperationException), body);
    }

    [Theory]
    [InlineData("/health", HttpStatusCode.OK, "Healthy")]
    [InlineData("/health/ready", HttpStatusCode.ServiceUnavailable, "Unhealthy")]
    public async Task L18_HealthWithLoginCookie_AnswersWhenDatabaseIsDown(
        string path, HttpStatusCode expected, string expectedBody)
    {
        var connectionString = database.NewDatabaseConnectionString();
        await using var db = DatabaseFixture.CreateContext(connectionString);
        await db.Database.MigrateAsync();
        var user = await db.AddUserWithPasswordAsync(Password);
        await using var factory = CreateFactory(connectionString, "Production");
        var client = CreateBrowser(factory);
        await LoginAsync(client, user.UserName!, Password);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/me")).StatusCode);

        await db.Database.EnsureDeletedAsync();

        var health = await client.GetAsync(path);
        Assert.Equal(expected, health.StatusCode);
        Assert.Equal(expectedBody, await health.Content.ReadAsStringAsync());
        // Web gọi /health từ tên miền khác nên vẫn cần header này.
        Assert.Equal([ApiFactory.WebOrigin], health.Headers.GetValues("Access-Control-Allow-Origin"));
        // Chắc chắn cookie được gửi đi và database đã tắt thật.
        Assert.Equal(HttpStatusCode.InternalServerError, (await client.GetAsync("/me")).StatusCode);
    }

    private static ApiFactory CreateFactory(string connectionString, string environment = "Development") => new()
    {
        Environment = environment,
        Settings = new()
        {
            ["ConnectionStrings:Default"] = connectionString,
            ["ConnectionStrings:Migrations"] = environment == "Development" ? "" : connectionString,
        },
    };

    private static HttpClient CreateBrowser(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory)
    {
        var client = factory.CreateClient(new()
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
        });
        client.DefaultRequestHeaders.Add("Origin", ApiFactory.WebOrigin);
        return client;
    }

    private static Task<HttpResponseMessage> LoginAsync(HttpClient client, string userName, string password) =>
        client.PostAsJsonAsync("/auth/login", new { userName, password });

    private async Task<(User User, HttpClient Client)> LoggedInAsync()
    {
        var user = await _db.AddUserWithPasswordAsync(Password);
        var client = CreateBrowser(_factory);
        var response = await LoginAsync(client, user.UserName!, Password);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (user, client);
    }

    private static async Task<JsonElement> AssertProblemAsync(
        HttpResponseMessage response, HttpStatusCode status, string? code = null)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        if (code is not null)
        {
            Assert.Equal(code, problem.GetProperty("code").GetString());
        }

        return problem;
    }

    private sealed class AdjustableClock : TimeProvider
    {
        public TimeSpan Offset { get; set; }

        public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + Offset;
    }

    // Gắn thêm endpoint chỉ dùng cho test vào sau đúng pipeline thật.
    private sealed class ExtraEndpoint(Action<IEndpointRouteBuilder> map) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            next(app);
            app.UseRouting();
            app.UseAuthorization();
            app.UseEndpoints(map);
        };
    }
}
