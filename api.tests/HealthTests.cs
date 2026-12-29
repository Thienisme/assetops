using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace AssetOps.Api.Tests;

public class HealthTests(WebApplicationFactory<Program> factory)
    : IClassFixture<WebApplicationFactory<Program>>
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

    [Fact]
    public async Task Health_ReturnsOk_WhenDatabaseIsUnreachable()
    {
        var client = factory
            .WithWebHostBuilder(builder => builder.UseSetting(
                "ConnectionStrings:Default", "Host=127.0.0.1;Port=1;Database=none;Username=none;Timeout=1"))
            .CreateClient();

        var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
