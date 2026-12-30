using System.Security.Claims;
using AssetOps.Api.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace AssetOps.Api.Features.Auth;

public static class AuthSetup
{
    public const string BranchIdClaim = "branch_id";

    private const string SecurityStampClaim = "security_stamp";

    public static void AddAuth(this WebApplicationBuilder builder)
    {
        builder.Services.AddIdentityCore<User>(options =>
            {
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            })
            .AddEntityFrameworkStores<AppDbContext>();

        // Ổ đĩa trên Render mất sau mỗi lần deploy. Mất khóa là mọi cookie đang dùng hết hiệu lực.
        builder.Services.AddDataProtection()
            .SetApplicationName("AssetOps")
            .PersistKeysToDbContext<AppDbContext>();

        builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
            .AddCookie(options =>
            {
                // Trình duyệt chỉ nhận cookie __Host- do chính host này đặt, nên subdomain khác không ghi đè được.
                options.Cookie.Name = builder.Environment.IsDevelopment() ? "assetops" : "__Host-assetops";
                options.Cookie.Path = "/";
                options.Cookie.HttpOnly = true;
                // Render nhận HTTPS rồi chuyển vào container bằng HTTP, nên không dựa vào scheme của request.
                options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
                options.Cookie.SameSite = SameSiteMode.Lax;
                options.ExpireTimeSpan = TimeSpan.FromHours(8);
                options.SlidingExpiration = true;
                options.Events.OnValidatePrincipal = ReloadUserAsync;
                options.Events.OnRedirectToLogin = context => SetStatus(context, StatusCodes.Status401Unauthorized);
                options.Events.OnRedirectToAccessDenied = context => SetStatus(context, StatusCodes.Status403Forbidden);
            });

        // Endpoint nào quên khai báo quyền thì vẫn cần đăng nhập.
        builder.Services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
    }

    // SameSite=Lax không chặn được subdomain khác của cùng tên miền, nên kiểm tra thêm Origin.
    public static void UseOriginCheck(this WebApplication app, IReadOnlyCollection<string> allowedOrigins)
    {
        app.Use(async (context, next) =>
        {
            var method = context.Request.Method;
            var isRead = HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method);
            if (isRead || allowedOrigins.Contains(context.Request.Headers.Origin.ToString()))
            {
                await next(context);
                return;
            }

            await TypedResults.Problem(
                    "Yêu cầu không đến từ trang web của AssetOps.",
                    statusCode: StatusCodes.Status403Forbidden,
                    extensions: new Dictionary<string, object?> { ["code"] = "ORIGIN_NOT_ALLOWED" })
                .ExecuteAsync(context);
        });
    }

    public static ClaimsPrincipal CreatePrincipal(User user)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.UserName!),
            new(ClaimTypes.Role, user.Role.ToString()),
            new(SecurityStampClaim, user.SecurityStamp!),
        };
        // Admin và Technician không thuộc cơ sở nào nên không có claim này.
        if (user.BranchId is { } branchId)
        {
            claims.Add(new(BranchIdClaim, branchId.ToString()));
        }

        return new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));
    }

    // Cookie chỉ cho biết ai đang gọi. Vai trò, cơ sở và tình trạng tài khoản lấy từ database ở mỗi request,
    // nên khóa tài khoản, đổi vai trò, đổi cơ sở hoặc đổi mật khẩu có hiệu lực ngay.
    private static async Task ReloadUserAsync(CookieValidatePrincipalContext context)
    {
        var db = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
        var id = Guid.Parse(context.Principal!.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var securityStamp = context.Principal!.FindFirstValue(SecurityStampClaim);

        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(
            u => u.Id == id && u.IsActive && u.SecurityStamp == securityStamp,
            context.HttpContext.RequestAborted);
        if (user is null)
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync();
            return;
        }

        context.ReplacePrincipal(CreatePrincipal(user));
    }

    private static Task SetStatus(RedirectContext<CookieAuthenticationOptions> context, int statusCode)
    {
        context.Response.StatusCode = statusCode;
        return Task.CompletedTask;
    }
}
