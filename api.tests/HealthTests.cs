using System.Net;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace AssetOps.Api.Tests;

public class HealthTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Health_ReturnsOk()
    {
        var client = factory.CreateClient();

        var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // Render gọi /health liên tục. Nếu nó chạy check database thì Neon không ngủ được.
    [Fact]
    public async Task Health_DoesNotRunRegisteredChecks()
    {
        var checkWasRun = false;
        var client = factory
            .WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
                services.AddHealthChecks().AddCheck("database", () =>
                {
                    checkWasRun = true;
                    return HealthCheckResult.Unhealthy();
                })))
            .CreateClient();

        var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(checkWasRun);
    }

    // ApiFactory mặc định trỏ tới một database không tồn tại.
    [Fact]
    public async Task L11_DatabaseIsDown_OnlyReadinessFails()
    {
        var client = factory.CreateClient();

        var health = await client.GetAsync("/health");
        var ready = await client.GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, ready.StatusCode);
    }
}
