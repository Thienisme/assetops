using AssetOps.Api.Data;
using AssetOps.Api.Features.Assets;
using AssetOps.Api.Features.Auth;
using AssetOps.Api.Features.Catalog;
using Microsoft.AspNetCore.Identity;

namespace AssetOps.Api.Tests.Data;

// Mã sinh ngẫu nhiên để các test dùng chung một database mà không đụng dữ liệu của nhau.
public static class TestData
{
    public static string UniqueCode(string prefix) => $"{prefix}-{Guid.NewGuid():N}".ToUpperInvariant();

    public static async Task<Branch> AddBranchAsync(this AppDbContext db)
    {
        var branch = new Branch { Code = UniqueCode("BR"), Name = "Cơ sở thử" };
        db.Add(branch);
        await db.SaveChangesAsync();
        return branch;
    }

    public static async Task<Room> AddRoomAsync(this AppDbContext db, Branch branch)
    {
        var room = new Room { BranchId = branch.Id, Code = UniqueCode("RM"), Name = "Phòng thử" };
        db.Add(room);
        await db.SaveChangesAsync();
        return room;
    }

    public static async Task<DeviceType> AddDeviceTypeAsync(this AppDbContext db)
    {
        var deviceType = new DeviceType { Code = UniqueCode("DT"), Name = "Máy điện tim" };
        db.Add(deviceType);
        await db.SaveChangesAsync();
        return deviceType;
    }

    public static async Task<User> AddUserAsync(this AppDbContext db, UserRole role, Guid? branchId)
    {
        var userName = UniqueCode("USER");
        var user = new User
        {
            UserName = userName,
            NormalizedUserName = userName,
            FullName = "Người dùng thử",
            Role = role,
            BranchId = branchId,
        };
        db.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    public static async Task<User> AddUserWithPasswordAsync(
        this AppDbContext db,
        string password,
        UserRole role = UserRole.Technician,
        bool isActive = true,
        bool lockoutEnabled = true)
    {
        var branchId = role is UserRole.Manager or UserRole.Employee ? (await db.AddBranchAsync()).Id : (Guid?)null;
        var user = await db.AddUserAsync(role, branchId);
        user.PasswordHash = new PasswordHasher<User>().HashPassword(user, password);
        user.SecurityStamp = Guid.NewGuid().ToString();
        user.IsActive = isActive;
        user.LockoutEnabled = lockoutEnabled;
        await db.SaveChangesAsync();
        return user;
    }

    public static async Task<Asset> AddAssetAsync(
        this AppDbContext db,
        Branch branch,
        Room? room = null,
        string? assetCode = null,
        Action<Asset>? configure = null)
    {
        var deviceType = await db.AddDeviceTypeAsync();
        var asset = new Asset
        {
            AssetCode = assetCode ?? UniqueCode("ECG"),
            Name = "Máy điện tim",
            DeviceTypeId = deviceType.Id,
            BranchId = branch.Id,
            RoomId = room?.Id,
            UpdatedAt = DateTimeOffset.UtcNow,
        };
        configure?.Invoke(asset);
        db.Add(asset);
        await db.SaveChangesAsync();
        return asset;
    }
}
