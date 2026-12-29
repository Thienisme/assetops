using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace AssetOps.Api.Tests;

public class CorsTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    private const string WebOrigin = "https://app.example.com";

    [Theory]
    [InlineData(WebOrigin, true)]
    [InlineData("https://evil.example.com", false)]
    public async Task Cors_OnlyAllowsConfiguredOrigin(string origin, bool isAllowed)
    {
        var client = factory
            .WithWebHostBuilder(builder => builder.UseSetting("Cors:AllowedOrigins:0", WebOrigin))
            .CreateClient();
        var request = new HttpRequestMessage(HttpMethod.Get, "/health");
        request.Headers.Add("Origin", origin);

        var response = await client.SendAsync(request);

        response.Headers.TryGetValues("Access-Control-Allow-Origin", out var allowedOrigins);
        Assert.Equal(isAllowed ? [WebOrigin] : [], allowedOrigins ?? []);
    }

    [Fact]
    public void Startup_InProductionWithoutCorsOrigins_Fails()
    {
        var production = factory.WithWebHostBuilder(builder => builder.UseEnvironment("Production"));

        var exception = Assert.Throws<InvalidOperationException>(() => production.CreateClient());

        Assert.Contains("Cors:AllowedOrigins", exception.Message);
    }
}
