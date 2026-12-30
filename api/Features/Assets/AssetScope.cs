using System.Security.Claims;
using AssetOps.Api.Features.Auth;

namespace AssetOps.Api.Features.Assets;

public static class AssetScope
{
    // Không dùng global query filter, vì job kiểm định chạy không có người dùng.
    // Đổi lại, endpoint nào đọc thiết bị cũng phải tự gọi hàm này.
    public static IQueryable<Asset> VisibleTo(this IQueryable<Asset> assets, ClaimsPrincipal user)
    {
        if (user.IsInRole(nameof(UserRole.Admin)) || user.IsInRole(nameof(UserRole.Technician)))
        {
            return assets;
        }

        var belongsToBranch = user.IsInRole(nameof(UserRole.Manager)) || user.IsInRole(nameof(UserRole.Employee));
        if (belongsToBranch && Guid.TryParse(user.FindFirstValue(AuthSetup.BranchIdClaim), out var branchId))
        {
            return assets.Where(a => a.BranchId == branchId);
        }

        // Vai trò lạ hoặc thiếu cơ sở là dữ liệu sai, nên không cho xem gì thay vì cho xem hết.
        return assets.Where(a => false);
    }
}
