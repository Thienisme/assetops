using Microsoft.AspNetCore.Diagnostics.HealthChecks;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddHealthChecks();

var app = builder.Build();

// /health chỉ trả lời "API còn sống không". Predicate trả false để bỏ qua mọi check
// đăng ký sau này, kể cả check database (sẽ nằm ở /health/ready).
app.MapHealthChecks("/health", new HealthCheckOptions { Predicate = _ => false });

app.Run();
