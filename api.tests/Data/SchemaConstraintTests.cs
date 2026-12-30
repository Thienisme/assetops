using System.Text.Json;
using AssetOps.Api.Data;
using AssetOps.Api.Features.Assets;
using AssetOps.Api.Features.Auth;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace AssetOps.Api.Tests.Data;

[Collection(DatabaseCollection.Name)]
public class SchemaConstraintTests(DatabaseFixture database)
{
    [Fact]
    public async Task B3_RoomOfAnotherBranch_IsRejected()
    {
        await using var db = database.CreateContext();
        var branchA = await db.AddBranchAsync();
        var branchB = await db.AddBranchAsync();
        var roomOfB = await db.AddRoomAsync(branchB);
        var assetOfA = await db.AddAssetAsync(branchA);

        await AssertRejectedAsync(
            "fk_assets_rooms_room_id_branch_id",
            () => db.Database.ExecuteSqlAsync($"UPDATE assets SET room_id = {roomOfB.Id} WHERE id = {assetOfA.Id}"));
    }

    [Theory]
    [InlineData(UserRole.Admin, false)]
    [InlineData(UserRole.Technician, false)]
    [InlineData(UserRole.Manager, true)]
    [InlineData(UserRole.Employee, true)]
    public async Task User_BranchMatchingRole_IsAccepted(UserRole role, bool hasBranch)
    {
        await using var db = database.CreateContext();
        var branch = await db.AddBranchAsync();

        var user = await db.AddUserAsync(role, hasBranch ? branch.Id : null);

        Assert.True(await db.Users.AnyAsync(u => u.Id == user.Id));
    }

    [Theory]
    [InlineData(UserRole.Admin, true)]
    [InlineData(UserRole.Technician, true)]
    [InlineData(UserRole.Manager, false)]
    [InlineData(UserRole.Employee, false)]
    public async Task User_BranchNotMatchingRole_IsRejected(UserRole role, bool hasBranch)
    {
        await using var db = database.CreateContext();
        var branch = await db.AddBranchAsync();

        await AssertRejectedAsync(
            "ck_users_role_branch",
            () => db.AddUserAsync(role, hasBranch ? branch.Id : null));
    }

    [Fact]
    public async Task User_UnknownRole_IsRejected()
    {
        await using var db = database.CreateContext();
        var user = await db.AddUserAsync(UserRole.Admin, branchId: null);

        await AssertRejectedAsync(
            "ck_users_role",
            () => db.Database.ExecuteSqlAsync($"UPDATE users SET role = 'Guest' WHERE id = {user.Id}"));
    }

    [Fact]
    public async Task AssetCode_ValidFormat_IsAccepted()
    {
        await using var db = database.CreateContext();
        var branch = await db.AddBranchAsync();

        var asset = await db.AddAssetAsync(branch, assetCode: "ECG-01");

        Assert.NotEqual(Guid.Empty, asset.PublicId);
    }

    [Theory]
    [InlineData("ecg-01")]
    [InlineData("ECG 01")]
    [InlineData("")]
    [InlineData("MÁY-01")]
    [InlineData("đ-01")]
    public async Task AssetCode_InvalidFormat_IsRejected(string assetCode)
    {
        await using var db = database.CreateContext();
        var branch = await db.AddBranchAsync();

        await AssertRejectedAsync(
            "ck_assets_asset_code_format",
            () => db.AddAssetAsync(branch, assetCode: assetCode));
    }

    [Theory]
    [InlineData("custody_state = 'InTransfer'", "ck_assets_in_transfer_no_room")]
    [InlineData("custody_state = 'Assigned', lifecycle_status = 'Disposed'", "ck_assets_disposed_custody")]
    [InlineData("custody_state = 'Lost'", "ck_assets_custody_state")]
    [InlineData("lifecycle_status = 'Archived'", "ck_assets_lifecycle_status")]
    [InlineData("condition = 'Broken'", "ck_assets_condition")]
    [InlineData("purchase_price = -1", "ck_assets_purchase_price")]
    public async Task Asset_InvalidState_IsRejected(string assignment, string constraint)
    {
        await using var db = database.CreateContext();
        var branch = await db.AddBranchAsync();
        var room = await db.AddRoomAsync(branch);
        var asset = await db.AddAssetAsync(branch, room);
        var sql = "UPDATE assets SET " + assignment + " WHERE id = {0}";

        await AssertRejectedAsync(constraint, () => db.Database.ExecuteSqlRawAsync(sql, asset.Id));
    }

    [Fact]
    public async Task DeviceType_ReviewDateWithoutReviewer_IsRejected()
    {
        await using var db = database.CreateContext();
        var deviceType = await db.AddDeviceTypeAsync();

        await AssertRejectedAsync(
            "ck_device_types_inspection_review",
            () => db.Database.ExecuteSqlAsync(
                $"UPDATE device_types SET inspection_reviewed_at = now() WHERE id = {deviceType.Id}"));
    }

    [Theory]
    [InlineData("assets", "asset_code", "ux_assets_asset_code")]
    [InlineData("assets", "public_id", "ux_assets_public_id")]
    [InlineData("branches", "code", "ux_branches_code")]
    [InlineData("rooms", "code", "ux_rooms_branch_id_code")]
    [InlineData("device_types", "code", "ux_device_types_code")]
    [InlineData("users", "normalized_user_name", "ux_users_normalized_user_name")]
    public async Task DuplicateValue_IsRejected(string table, string column, string constraint)
    {
        await using var db = database.CreateContext();
        var (firstId, secondId) = await AddTwoRowsAsync(db, table);
        var sql = $"UPDATE {table} SET {column} = (SELECT {column} FROM {table} WHERE id = {{0}}) WHERE id = {{1}}";

        await AssertRejectedAsync(constraint, () => db.Database.ExecuteSqlRawAsync(sql, firstId, secondId));
    }

    [Fact]
    public async Task RoomCode_SameCodeInAnotherBranch_IsAccepted()
    {
        await using var db = database.CreateContext();
        var room = await db.AddRoomAsync(await db.AddBranchAsync());
        var otherRoom = await db.AddRoomAsync(await db.AddBranchAsync());

        var updatedRows = await db.Database.ExecuteSqlAsync(
            $"UPDATE rooms SET code = {room.Code} WHERE id = {otherRoom.Id}");

        Assert.Equal(1, updatedRows);
    }

    [Fact]
    public async Task DeletingReferencedRow_IsRestricted()
    {
        await using var db = database.CreateContext();
        var branchWithRoom = await db.AddBranchAsync();
        var branchWithUser = await db.AddBranchAsync();
        var branchWithAsset = await db.AddBranchAsync();
        var room = await db.AddRoomAsync(branchWithRoom);
        await db.AddUserAsync(UserRole.Manager, branchWithUser.Id);
        var asset = await db.AddAssetAsync(branchWithAsset);

        var branchOfRoomedAsset = await db.AddBranchAsync();
        var usedRoom = await db.AddRoomAsync(branchOfRoomedAsset);
        await db.AddAssetAsync(branchOfRoomedAsset, usedRoom);

        var reviewer = await db.AddUserAsync(UserRole.Admin, branchId: null);
        var reviewedType = await db.AddDeviceTypeAsync();
        await db.Database.ExecuteSqlAsync(
            $"UPDATE device_types SET inspection_reviewed_at = now(), inspection_reviewed_by = {reviewer.Id} WHERE id = {reviewedType.Id}");

        var actor = await db.AddUserAsync(UserRole.Admin, branchId: null);
        var assetWithHistory = await db.AddAssetAsync(branchWithAsset);
        db.Add(new AssetEvent
        {
            AssetId = assetWithHistory.Id,
            Type = AssetEventType.Created,
            ActorId = actor.Id,
            OccurredAt = DateTimeOffset.UtcNow,
            Changes = JsonSerializer.SerializeToElement(new { }),
        });
        await db.SaveChangesAsync();

        await AssertDeleteRestrictedAsync(db, "branches", room.BranchId, "fk_rooms_branches_branch_id");
        await AssertDeleteRestrictedAsync(db, "branches", branchWithUser.Id, "fk_users_branches_branch_id");
        await AssertDeleteRestrictedAsync(db, "branches", branchWithAsset.Id, "fk_assets_branches_branch_id");
        await AssertDeleteRestrictedAsync(db, "rooms", usedRoom.Id, "fk_assets_rooms_room_id_branch_id");
        await AssertDeleteRestrictedAsync(db, "device_types", asset.DeviceTypeId, "fk_assets_device_types_device_type_id");
        await AssertDeleteRestrictedAsync(db, "users", reviewer.Id, "fk_device_types_users_inspection_reviewed_by");
        await AssertDeleteRestrictedAsync(db, "assets", assetWithHistory.Id, "fk_asset_events_assets_asset_id");
        await AssertDeleteRestrictedAsync(db, "users", actor.Id, "fk_asset_events_users_actor_id");
    }

    private static async Task<(Guid First, Guid Second)> AddTwoRowsAsync(AppDbContext db, string table)
    {
        var branch = await db.AddBranchAsync();
        return table switch
        {
            "assets" => ((await db.AddAssetAsync(branch)).Id, (await db.AddAssetAsync(branch)).Id),
            "branches" => (branch.Id, (await db.AddBranchAsync()).Id),
            "rooms" => ((await db.AddRoomAsync(branch)).Id, (await db.AddRoomAsync(branch)).Id),
            "device_types" => ((await db.AddDeviceTypeAsync()).Id, (await db.AddDeviceTypeAsync()).Id),
            "users" => ((await db.AddUserAsync(UserRole.Admin, null)).Id, (await db.AddUserAsync(UserRole.Admin, null)).Id),
            _ => throw new ArgumentOutOfRangeException(nameof(table), table, "Chưa có dữ liệu mẫu cho bảng này."),
        };
    }

    private static async Task AssertDeleteRestrictedAsync(AppDbContext db, string table, Guid id, string constraint)
    {
        var sql = "DELETE FROM " + table + " WHERE id = {0}";

        var exception = await AssertRejectedAsync(constraint, () => db.Database.ExecuteSqlRawAsync(sql, id));

        // PostgreSQL 18 dùng mã riêng cho RESTRICT, khác với mã của NO ACTION.
        Assert.Equal(PostgresErrorCodes.RestrictViolation, exception.SqlState);
    }

    // Kiểm tra đúng tên ràng buộc, để test không xanh nhờ một lỗi khác.
    private static async Task<PostgresException> AssertRejectedAsync(string constraint, Func<Task> action)
    {
        var exception = await Assert.ThrowsAnyAsync<Exception>(action);
        var postgresException = Assert.IsType<PostgresException>(
            exception is DbUpdateException ? exception.InnerException : exception);

        Assert.Equal(constraint, postgresException.ConstraintName);
        return postgresException;
    }
}
