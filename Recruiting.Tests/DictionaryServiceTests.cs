using Microsoft.EntityFrameworkCore;
using Recruiting.Models;
using Recruiting.Services;

namespace Recruiting.Tests;

public class DictionaryServiceTests
{
    private static DataBaseContext CreateInMemoryDb()
    {
        var options = new DbContextOptionsBuilder<DataBaseContext>()
            .UseInMemoryDatabase($"DictTests_{Guid.NewGuid()}")
            .Options;

        return new DataBaseContext(options);
    }

    [Fact]
    public async Task AddSkillAsync_EmptyName_ReturnsFailure()
    {
        await using var db = CreateInMemoryDb();
        var service = new DictionaryService(db);

        var (success, error, item) = await service.AddSkillAsync("   ");

        Assert.False(success);
        Assert.NotNull(error);
        Assert.Null(item);
    }

    [Fact]
    public async Task AddSkillAsync_DuplicateCaseInsensitive_ReturnsExistingWithoutCreatingDuplicate()
    {
        await using var db = CreateInMemoryDb();
        var service = new DictionaryService(db);

        var first = await service.AddSkillAsync("PostgreSQL");
        var second = await service.AddSkillAsync("  postgresql ");

        Assert.True(first.Success);
        Assert.True(second.Success);
        Assert.Equal(first.Item!.Id, second.Item!.Id);
        Assert.Single(await db.Skills.ToListAsync());
    }

    [Fact]
    public async Task UpdateCityAsync_DuplicateName_ReturnsFailure()
    {
        await using var db = CreateInMemoryDb();
        db.Cities.AddRange(
            new City { Id = 1, Name = "Москва" },
            new City { Id = 2, Name = "Казань" });
        await db.SaveChangesAsync();

        var service = new DictionaryService(db);
        var (success, error, _) = await service.UpdateCityAsync(2, "москва");

        Assert.False(success);
        Assert.NotNull(error);
    }

    [Fact]
    public async Task DeleteSkillAsync_UsedInVacancy_ReturnsFailure()
    {
        await using var db = CreateInMemoryDb();
        db.Skills.Add(new Skill { Id = 1, Name = "C#" });
        db.VacancySkills.Add(new VacancySkill { Id = 1, VacancyId = 10, SkillId = 1, IsRequired = true });
        await db.SaveChangesAsync();

        var service = new DictionaryService(db);
        var (success, error) = await service.DeleteSkillAsync(1);

        Assert.False(success);
        Assert.NotNull(error);
        Assert.Single(await db.Skills.ToListAsync());
    }

    [Fact]
    public async Task DeleteCityAsync_UnusedCity_DeletesSuccessfully()
    {
        await using var db = CreateInMemoryDb();
        db.Cities.Add(new City { Id = 1, Name = "Томск" });
        await db.SaveChangesAsync();

        var service = new DictionaryService(db);
        var (success, error) = await service.DeleteCityAsync(1);

        Assert.True(success, error);
        Assert.Empty(await db.Cities.ToListAsync());
    }
}
