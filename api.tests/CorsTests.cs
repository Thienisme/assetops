using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace AssetOps.Api.Tests;

public class CorsTests
{
    [Theory]
    [InlineData(ApiFactory.WebOrigin, true)]
    [InlineData("https://evil.example.com", false)]
    public async Task Cors_OnlyAllowsConfiguredOrigin(string origin, bool isAllowed)
    {
        await using var factory = new ApiFactory();
        var client = factory.CreateClient();
        var request = new HttpRequestMessage(HttpMethod.Get, "/health");
        request.Headers.Add("Origin", origin);

        var response = await client.SendAsync(request);

        response.Headers.TryGetValues("Access-Control-Allow-Origin", out var allowedOrigins);
        Assert.Equal(isAllowed ? [origin] : [], allowedOrigins ?? []);
        // Thiếu header này thì trình duyệt không gửi cookie và không cho đọc câu trả lời.
        response.Headers.TryGetValues("Access-Control-Allow-Credentials", out var allowCredentials);
        Assert.Equal(isAllowed ? ["true"] : [], allowCredentials ?? []);
    }

    [Fact]
    public void Startup_InProductionWithoutCorsOrigins_Fails()
    {
        using var factory = new WebApplicationFactory<Program>();
        var production = factory.WithWebHostBuilder(builder => builder.UseEnvironment("Production"));

        var exception = Assert.Throws<InvalidOperationException>(() => production.CreateClient());

        Assert.Contains("Cors:AllowedOrigins", exception.Message);
    }
}
