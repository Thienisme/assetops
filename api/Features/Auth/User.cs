using Microsoft.AspNetCore.Identity;

namespace AssetOps.Api.Features.Auth;

public class User : IdentityUser<Guid>
{
    public required string FullName { get; set; }
    public required UserRole Role { get; set; }
    public Guid? BranchId { get; set; }
    public bool IsActive { get; set; } = true;
}
