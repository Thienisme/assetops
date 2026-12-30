using System.Security.Claims;
using AssetOps.Api.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace AssetOps.Api.Features.Auth;

public record LoginRequest(string? UserName, string? Password);

public record BranchSummary(Guid Id, string Code, string Name);

public record MeResponse(Guid Id, string UserName, string FullName, string Role, BranchSummary? Branch);

public static class AuthEndpoints
{
    public static void MapAuth(this IEndpointRouteBuilder app)
    {
        app.MapPost("/auth/login", LoginAsync).AllowAnonymous();
        app.MapPost("/auth/logout", (Delegate)LogoutAsync);
        app.MapGet("/me", GetMeAsync);
    }

    private static async Task<Results<Ok<MeResponse>, ProblemHttpResult>> LoginAsync(
        LoginRequest request, UserManager<User> users, AppDbContext db, HttpContext http)
    {
        if (string.IsNullOrEmpty(request.UserName) || string.IsNullOrEmpty(request.Password))
        {
            return InvalidCredentials();
        }

        var user = await users.FindByNameAsync(request.UserName);
        // Đang bị khóa tạm thì không xét mật khẩu, và không báo khác đi: nếu không, người dò mật khẩu
        // vẫn biết được lần thử nào đúng.
        if (user is null || await users.IsLockedOutAsync(user))
        {
            return InvalidCredentials();
        }

        if (!await users.CheckPasswordAsync(user, request.Password))
        {
            if (user.LockoutEnabled)
            {
                await users.AccessFailedAsync(user);
            }

            return InvalidCredentials();
        }

        if (!user.IsActive)
        {
            return Unauthorized("ACCOUNT_DISABLED", "Tài khoản đã bị khóa. Vui lòng liên hệ quản trị viên.");
        }

        await users.ResetAccessFailedCountAsync(user);
        await http.SignInAsync(AuthSetup.CreatePrincipal(user));
        return TypedResults.Ok(await LoadMeAsync(db, user.Id, http.RequestAborted));
    }

    private static async Task<NoContent> LogoutAsync(HttpContext http)
    {
        await http.SignOutAsync();
        return TypedResults.NoContent();
    }

    private static async Task<Ok<MeResponse>> GetMeAsync(
        ClaimsPrincipal principal, AppDbContext db, CancellationToken cancellationToken)
    {
        var id = Guid.Parse(principal.FindFirstValue(ClaimTypes.NameIdentifier)!);
        return TypedResults.Ok(await LoadMeAsync(db, id, cancellationToken));
    }

    private static Task<MeResponse> LoadMeAsync(AppDbContext db, Guid id, CancellationToken cancellationToken) =>
        db.Users
            .Where(u => u.Id == id)
            .Select(u => new MeResponse(
                u.Id,
                u.UserName!,
                u.FullName,
                u.Role.ToString(),
                db.Branches
                    .Where(b => b.Id == u.BranchId)
                    .Select(b => new BranchSummary(b.Id, b.Code, b.Name))
                    .SingleOrDefault()))
            .SingleAsync(cancellationToken);

    private static ProblemHttpResult InvalidCredentials() => Unauthorized(
        "INVALID_CREDENTIALS",
        "Sai tên đăng nhập hoặc mật khẩu. Nếu đã nhập sai nhiều lần, hãy thử lại sau 15 phút.");

    private static ProblemHttpResult Unauthorized(string code, string detail) => TypedResults.Problem(
        detail,
        statusCode: StatusCodes.Status401Unauthorized,
        extensions: new Dictionary<string, object?> { ["code"] = code });
}
