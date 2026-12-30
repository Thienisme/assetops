using AssetOps.Api.Features.Auth;
using AssetOps.Api.Features.Catalog;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace AssetOps.Api.Data;

public static class SeedData
{
    public static async Task EnsureCreatedAsync(
        AppDbContext db, UserManager<User> users, string demoPassword, string adminPassword)
    {
        if (await db.Users.AnyAsync())
        {
            return;
        }

        // UserManager tự lưu từng tài khoản. Gộp lại để lỗi giữa chừng không để lại dữ liệu thiếu,
        // vì lần sau thấy đã có tài khoản thì sẽ bỏ qua.
        await using var transaction = await db.Database.BeginTransactionAsync();

        var branch1 = new Branch { Code = "CS1", Name = "Cơ sở Quận 1" };
        var branch2 = new Branch { Code = "CS2", Name = "Cơ sở Thủ Đức" };
        db.AddRange(branch1, branch2);
        await db.SaveChangesAsync();
        foreach (var branch in new[] { branch1, branch2 })
        {
            db.AddRange(
                new Room { BranchId = branch.Id, Code = "PK01", Name = "Phòng khám 1" },
                new Room { BranchId = branch.Id, Code = "CDHA", Name = "Phòng chẩn đoán hình ảnh" },
                new Room { BranchId = branch.Id, Code = "KHO", Name = "Kho thiết bị", IsStorage = true });
        }

        await db.SaveChangesAsync();

        await CreateUserAsync("admin", "Quản trị viên", UserRole.Admin, branch: null, adminPassword);
        await CreateUserAsync("technician", "Kỹ thuật viên", UserRole.Technician, branch: null, demoPassword);
        await CreateUserAsync("manager.cs1", "Quản lý thiết bị CS1", UserRole.Manager, branch1, demoPassword);
        await CreateUserAsync("manager.cs2", "Quản lý thiết bị CS2", UserRole.Manager, branch2, demoPassword);
        await CreateUserAsync("employee.cs1", "Nhân viên CS1", UserRole.Employee, branch1, demoPassword);
        await CreateUserAsync("employee.cs2", "Nhân viên CS2", UserRole.Employee, branch2, demoPassword);

        await transaction.CommitAsync();

        async Task CreateUserAsync(string userName, string fullName, UserRole role, Branch? branch, string password)
        {
            var user = new User { UserName = userName, FullName = fullName, Role = role, BranchId = branch?.Id };
            var result = await users.CreateAsync(user, password);
            if (result.Succeeded && role != UserRole.Admin)
            {
                // CreateAsync luôn bật khóa tạm. Mật khẩu demo công khai, nên nếu để bật thì ai cũng khóa được
                // tài khoản demo của người khác.
                result = await users.SetLockoutEnabledAsync(user, false);
            }

            if (!result.Succeeded)
            {
                var setting = role == UserRole.Admin ? "Seed:AdminPassword" : "Seed:DemoPassword";
                throw new InvalidOperationException(
                    $"Không tạo được tài khoản {userName}. Kiểm tra {setting}: "
                    + string.Join(", ", result.Errors.Select(e => e.Code)));
            }
        }
    }

    // Tách khỏi bước tạo tài khoản, vì database đã deploy có tài khoản từ trước khi có loại thiết bị.
    // Không điền thông tin rà soát kiểm định: đó là việc của người có nghiệp vụ.
    public static async Task EnsureDeviceTypesAsync(AppDbContext db)
    {
        if (await db.DeviceTypes.AnyAsync())
        {
            return;
        }

        db.AddRange(
            new DeviceType { Code = "ECG", Name = "Máy điện tim" },
            new DeviceType { Code = "BP", Name = "Huyết áp kế" },
            new DeviceType { Code = "THERMO", Name = "Nhiệt kế y học" },
            new DeviceType { Code = "ULTRASOUND", Name = "Máy siêu âm" },
            new DeviceType { Code = "DEFIB", Name = "Máy phá rung tim" },
            new DeviceType { Code = "LAMP", Name = "Đèn mổ" },
            new DeviceType { Code = "AUTOCLAVE", Name = "Nồi hấp tiệt trùng" },
            new DeviceType { Code = "CENTRIFUGE", Name = "Máy ly tâm" });
        await db.SaveChangesAsync();
    }
}
