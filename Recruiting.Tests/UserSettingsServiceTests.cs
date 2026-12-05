using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Moq;
using Recruiting.Interfaces;
using Recruiting.Models;
using Recruiting.Services;

namespace Recruiting.Tests;

public class UserSettingsServiceTests
{
    private static DataBaseContext CreateInMemoryDb()
    {
        var options = new DbContextOptionsBuilder<DataBaseContext>()
            .UseInMemoryDatabase($"SettingsTests_{Guid.NewGuid()}")
            .Options;

        return new DataBaseContext(options);
    }

    private static UserSettingsService CreateService(DataBaseContext db, int userId = 1)
    {
        var currentUser = new Mock<ICurrentUserService>();
        currentUser.SetupGet(x => x.UserId).Returns(userId);
        var provider = new EphemeralDataProtectionProvider();
        return new UserSettingsService(db, currentUser.Object, provider);
    }

    [Fact]
    public async Task SaveAndDecryptHhToken_RoundTripsEncryptedValue()
    {
        await using var db = CreateInMemoryDb();
        var service = CreateService(db, userId: 7);

        await service.SaveHhTokenForUserAsync(7, "  hh-secret-token-123  ");

        var entity = await db.UserSettings.FirstAsync(s => s.UserId == 7);
        Assert.NotNull(entity.HhTokenEncrypted);
        Assert.NotEqual("hh-secret-token-123", entity.HhTokenEncrypted);

        var decrypted = await service.GetDecryptedHhTokenAsync(7);
        Assert.Equal("hh-secret-token-123", decrypted);
    }

    [Fact]
    public async Task GetDecryptedHhTokenAsync_CorruptedCiphertext_ReturnsNull()
    {
        await using var db = CreateInMemoryDb();
        db.UserSettings.Add(new UserSetting
        {
            UserId = 7,
            HhTokenEncrypted = "not-a-valid-protected-payload",
            UpdatedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync();

        var service = CreateService(db, userId: 7);
        var token = await service.GetDecryptedHhTokenAsync(7);

        Assert.Null(token);
    }

    [Fact]
    public async Task DeleteHhTokenAsync_ClearsStoredToken()
    {
        await using var db = CreateInMemoryDb();
        var service = CreateService(db, userId: 7);
        await service.SaveHhTokenForUserAsync(7, "hh-secret-token-123");

        await service.DeleteHhTokenAsync();

        var dto = await service.GetSettingsAsync();
        Assert.False(dto.HasHhToken);
        Assert.Null(await service.GetDecryptedHhTokenAsync(7));
    }
}
