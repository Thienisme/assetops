using System.Security.Claims;

namespace AssetOps.Api.Features.Auth;

public static class BranchScope
{
    public static bool SeesAllBranches(this ClaimsPrincipal user) =>
        user.IsInRole(nameof(UserRole.Admin)) || user.IsInRole(nameof(UserRole.Technician));

    // Trả null khi vai trò lạ hoặc thiếu cơ sở. Nơi gọi phải hiểu null là "không thấy gì", không phải "thấy hết".
    public static Guid? OwnBranchId(this ClaimsPrincipal user)
    {
        var belongsToBranch = user.IsInRole(nameof(UserRole.Manager)) || user.IsInRole(nameof(UserRole.Employee));
        return belongsToBranch && Guid.TryParse(user.FindFirstValue(AuthSetup.BranchIdClaim), out var branchId)
            ? branchId
            : null;
    }
}
