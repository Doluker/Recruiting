using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Moq;
using Recruiting.Interfaces;
using Recruiting.Models;
using Recruiting.Services;
using Recruiting.Shared.DTOs;
using Recruiting.Shared.Enums;

namespace Recruiting.Tests;

public class AuthServiceTests
{
    private static DataBaseContext CreateInMemoryDb()
    {
        var options = new DbContextOptionsBuilder<DataBaseContext>()
            .UseInMemoryDatabase($"AuthTests_{Guid.NewGuid()}")
            .Options;

        var db = new DataBaseContext(options);
        db.Roles.AddRange(
            new Role { Id = (int)RoleEnum.Admin, Name = "Admin" },
            new Role { Id = (int)RoleEnum.Hr, Name = "HR" });
        db.SaveChanges();
        return db;
    }

    private static AuthService CreateService(DataBaseContext db, int? currentUserId = null)
    {
        var httpAccessor = new Mock<IHttpContextAccessor>();
        httpAccessor.SetupGet(x => x.HttpContext).Returns((HttpContext?)null);

        var currentUser = new Mock<ICurrentUserService>();
        currentUser.SetupGet(x => x.UserId).Returns(currentUserId);

        var storage = new Mock<IStorageService>();
        return new AuthService(db, httpAccessor.Object, currentUser.Object, storage.Object);
    }

    [Fact]
    public async Task RegisterAsync_ShortPassword_ReturnsFailure()
    {
        await using var db = CreateInMemoryDb();
        var service = CreateService(db);

        var (success, error, user) = await service.RegisterAsync(new RegisterRequest("hr@test.ru", "hr1", "123"));

        Assert.False(success);
        Assert.NotNull(error);
        Assert.Null(user);
    }

    [Fact]
    public async Task RegisterAsync_ValidData_CreatesHrUserWithHashedPassword()
    {
        await using var db = CreateInMemoryDb();
        var service = CreateService(db);

        var (success, error, user) = await service.RegisterAsync(new RegisterRequest("HR@Test.ru", "hr_user", "secret123"));

        Assert.True(success, error);
        Assert.NotNull(user);
        Assert.Equal("hr@test.ru", user.Email);
        Assert.Equal("HR", user.RoleName);

        var entity = await db.Users.FirstAsync(u => u.Id == user.Id);
        Assert.True(BCrypt.Net.BCrypt.Verify("secret123", entity.PasswordHash));
    }

    [Fact]
    public async Task RegisterAsync_DuplicateEmail_ReturnsFailure()
    {
        await using var db = CreateInMemoryDb();
        var service = CreateService(db);

        await service.RegisterAsync(new RegisterRequest("dup@test.ru", "user1", "secret123"));
        var (success, error, _) = await service.RegisterAsync(new RegisterRequest("DUP@test.ru", "user2", "secret123"));

        Assert.False(success);
        Assert.NotNull(error);
    }

    [Fact]
    public async Task LoginAsync_WrongPassword_ReturnsFailure()
    {
        await using var db = CreateInMemoryDb();
        var service = CreateService(db);
        await service.RegisterAsync(new RegisterRequest("user@test.ru", "user1", "secret123"));

        var (success, error, user) = await service.LoginAsync(new LoginRequest("user@test.ru", "wrong"));

        Assert.False(success);
        Assert.NotNull(error);
        Assert.Null(user);
    }

    [Fact]
    public async Task LoginAsync_InactiveUser_ReturnsBlockedError()
    {
        await using var db = CreateInMemoryDb();
        db.Users.Add(new User
        {
            Email = "blocked@test.ru",
            UserName = "blocked",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("secret123"),
            RoleId = (int)RoleEnum.Hr,
            IsActive = false
        });
        await db.SaveChangesAsync();

        var service = CreateService(db);
        var (success, error, _) = await service.LoginAsync(new LoginRequest("blocked@test.ru", "secret123"));

        Assert.False(success);
        Assert.Equal("Аккаунт заблокирован", error);
    }

    [Fact]
    public async Task ChangePasswordAsync_ValidOldPassword_UpdatesHash()
    {
        await using var db = CreateInMemoryDb();
        var user = new User
        {
            Id = 5,
            Email = "cp@test.ru",
            UserName = "cp_user",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("oldpass"),
            RoleId = (int)RoleEnum.Hr,
            IsActive = true
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();

        var service = CreateService(db, currentUserId: 5);
        var (success, error) = await service.ChangePasswordAsync(new ChangePasswordRequest("oldpass", "newpass123"));

        Assert.True(success, error);
        var updated = await db.Users.FirstAsync(u => u.Id == 5);
        Assert.True(BCrypt.Net.BCrypt.Verify("newpass123", updated.PasswordHash));
    }
}
