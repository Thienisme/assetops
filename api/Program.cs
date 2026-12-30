using AssetOps.Api.Data;
using AssetOps.Api.Features.Auth;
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
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("postgres");
builder.AddAuth();

var app = builder.Build();

await app.PrepareDatabaseAsync();

// Cho 401, 403 và 404 có nội dung ProblemDetails thay vì rỗng.
app.UseStatusCodePages();
app.UseCors();
app.UseOriginCheck(allowedOrigins);
app.UseAuthentication();
app.UseAuthorization();

// /health chỉ trả lời "API còn sống không" và là health check của Render. Predicate trả false để
// bỏ qua check database, nếu không Neon không ngủ được.
app.MapHealthChecks("/health", new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();
app.MapHealthChecks("/health/ready").AllowAnonymous();
app.MapAuth();

app.Run();
