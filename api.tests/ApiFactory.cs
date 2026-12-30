using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace AssetOps.Api.Tests;

public class ApiFactory : WebApplicationFactory<Program>
{
    public const string WebOrigin = "https://web.example.com";

    // Che các giá trị có thể nằm trong user-secrets của máy dev, để kết quả test giống nhau trên mọi máy.
    private static readonly Dictionary<string, string> Defaults = new()
    {
        ["Cors:AllowedOrigins:0"] = WebOrigin,
        ["ConnectionStrings:Default"] = "Host=127.0.0.1;Port=1;Database=none;Username=none;Timeout=1",
        ["ConnectionStrings:Migrations"] = "",
        ["Seed:DemoPassword"] = "",
        ["Seed:AdminPassword"] = "",
    };

    public ApiFactory()
    {
        // Cookie có cờ Secure nên client chỉ gửi lại khi địa chỉ là https.
        ClientOptions.BaseAddress = new Uri("https://localhost");
        ClientOptions.AllowAutoRedirect = false;
    }

    public string Environment { get; init; } = "Development";

    public Dictionary<string, string> Settings { get; init; } = [];

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(Environment);
        foreach (var (key, value) in Defaults.Concat(Settings))
        {
            builder.UseSetting(key, value);
        }
    }
}

public static class LoginExtensions
{
    public static async Task<HttpClient> CreateLoggedInClientAsync(
        this WebApplicationFactory<Program> factory, string userName, string password)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("Origin", ApiFactory.WebOrigin);
        var response = await client.PostAsJsonAsync("/auth/login", new { userName, password });
        response.EnsureSuccessStatusCode();
        return client;
    }
}
