using AssetOps.Api.Features.Auth;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace AssetOps.Api.Data;

public static class DatabaseStartup
{
    // Chạy trước khi API mở cổng. Lỗi ở đây làm container dừng, Render hủy bản deploy và giữ bản cũ.
    public static async Task PrepareDatabaseAsync(this WebApplication app)
    {
        var migrations = app.Configuration.GetConnectionString("Migrations");
        if (!app.Environment.IsDevelopment())
        {
            RequireConnectionString(app.Configuration, "Default");
            RequireConnectionString(app.Configuration, "Migrations");
        }

        // Local chạy migration bằng dotnet ef, nên thường không đặt biến này.
        if (!string.IsNullOrEmpty(migrations))
        {
            // Migration cần một phiên database liên tục, còn chuỗi pooled của Neon thì không giữ phiên.
            var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(migrations).Options;
            await using var db = new AppDbContext(options);
            await db.Database.MigrateAsync();
        }

        var demoPassword = app.Configuration["Seed:DemoPassword"];
        var adminPassword = app.Configuration["Seed:AdminPassword"];
        if (string.IsNullOrEmpty(demoPassword) && string.IsNullOrEmpty(adminPassword))
        {
            return;
        }

        if (string.IsNullOrEmpty(demoPassword) || string.IsNullOrEmpty(adminPassword) || demoPassword == adminPassword)
        {
            throw new InvalidOperationException(
                "Seed:DemoPassword và Seed:AdminPassword phải cùng có giá trị và khác nhau, vì mật khẩu demo là công khai.");
        }

        await using var scope = app.Services.CreateAsyncScope();
        var seedDb = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await SeedData.EnsureCreatedAsync(
            seedDb,
            scope.ServiceProvider.GetRequiredService<UserManager<User>>(),
            demoPassword,
            adminPassword);
        await SeedData.EnsureDeviceTypesAsync(seedDb);
    }

    private static void RequireConnectionString(IConfiguration configuration, string name)
    {
        if (string.IsNullOrEmpty(configuration.GetConnectionString(name)))
        {
            throw new InvalidOperationException(
                $"Thiếu ConnectionStrings:{name}. Đặt biến môi trường ConnectionStrings__{name}, xem README.md.");
        }
    }
}
