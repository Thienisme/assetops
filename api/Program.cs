using AssetOps.Api.Data;
using AssetOps.Api.Features.Assets;
using AssetOps.Api.Features.Auth;
using AssetOps.Api.Features.Catalog;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// Hàm này chỉ chạy khi có code cần AppDbContext, nên API vẫn khởi động khi thiếu connection string.
builder.Services.AddDbContext<AppDbContext>((services, options) =>
{
    var connectionString = services.GetRequiredService<IConfiguration>().GetConnectionString("Default")
        ?? throw new InvalidOperationException("Thiếu ConnectionStrings:Default. Xem mục Chạy local trong README.md.");
    options.UseNpgsql(connectionString);
});

// Danh sách này dùng cho cả CORS và kiểm tra Origin. Thiếu nó thì trình duyệt chặn mọi request và web
// chỉ hiện "đang khởi động", nên dừng ngay để thấy nguyên nhân.
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
if (allowedOrigins.Length == 0)
{
    throw new InvalidOperationException("Thiếu Cors:AllowedOrigins. Đặt biến môi trường Cors__AllowedOrigins__0 là địa chỉ của web.");
}

builder.Services.AddCors(options => options.AddDefaultPolicy(policy =>
    policy.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod().AllowCredentials()));

builder.Services.AddProblemDetails();
// Mặc định khi chạy Development, JSON hoặc tham số sai làm API trả 500. Cho giống production: 400.
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = false);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("postgres");
builder.AddAuth();

var app = builder.Build();

await app.PrepareDatabaseAsync();

// Lỗi chưa xử lý trả 500 dạng ProblemDetails, không kèm nội dung exception.
app.UseExceptionHandler();
// Cho 401, 403 và 404 có nội dung ProblemDetails thay vì rỗng.
app.UseStatusCodePages();
app.UseCors();
app.UseOriginCheck(allowedOrigins);
// Phải đứng sau UseCors: /health kết thúc ngay ở bước này mà web vẫn cần header CORS của nó.
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();

// /health chỉ trả lời "API còn sống không" và là health check của Render. Predicate trả false để
// bỏ qua check database, nếu không Neon không ngủ được. Cả hai endpoint dùng ShortCircuit để bỏ qua
// bước xác thực cookie, vì bước đó cũng đọc database và sẽ lỗi khi database tắt.
app.MapHealthChecks("/health", new HealthCheckOptions { Predicate = _ => false })
    .AllowAnonymous()
    .ShortCircuit();
app.MapHealthChecks("/health/ready").AllowAnonymous().ShortCircuit();
app.MapAuth();
app.MapAssets();
app.MapCatalog();

app.Run();
