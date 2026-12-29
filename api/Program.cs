using AssetOps.Api.Data;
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

// Local đi qua proxy của Vite nên không cần CORS. Ở nơi khác, thiếu cấu hình này thì trình duyệt chặn
// mọi request và web chỉ hiện "đang khởi động", nên dừng ngay để thấy nguyên nhân.
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
if (allowedOrigins.Length == 0 && !builder.Environment.IsDevelopment())
{
    throw new InvalidOperationException("Thiếu Cors:AllowedOrigins. Đặt biến môi trường Cors__AllowedOrigins__0 là địa chỉ của web.");
}

builder.Services.AddCors(options => options.AddDefaultPolicy(policy =>
    policy.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod()));

builder.Services.AddHealthChecks();

var app = builder.Build();

app.UseCors();

// /health chỉ trả lời "API còn sống không". Predicate trả false để bỏ qua mọi check
// đăng ký sau này, kể cả check database (sẽ nằm ở /health/ready).
app.MapHealthChecks("/health", new HealthCheckOptions { Predicate = _ => false });

app.Run();
