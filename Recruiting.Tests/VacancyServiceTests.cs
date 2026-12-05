using Microsoft.EntityFrameworkCore;
using Moq;
using Recruiting.Interfaces;
using Recruiting.Models;
using Recruiting.Services;
using Recruiting.Shared.DTOs;
using Recruiting.Shared.Enums;

namespace Recruiting.Tests;

public class VacancyServiceTests
{
    private static DataBaseContext CreateInMemoryDb()
    {
        var options = new DbContextOptionsBuilder<DataBaseContext>()
            .UseInMemoryDatabase($"VacancyTests_{Guid.NewGuid()}")
            .Options;

        var db = new DataBaseContext(options);
        db.VacancyStatuses.AddRange(
            new VacancyStatus { Id = (int)VacancyStatusEnum.Draft, Name = "Draft" },
            new VacancyStatus { Id = (int)VacancyStatusEnum.Active, Name = "Active" });
        db.Sources.Add(new Source { Id = (int)SourceEnum.Manual, Name = "Manual" });
        db.Skills.AddRange(
            new Skill { Id = 1, Name = "C#" },
            new Skill { Id = 2, Name = "PostgreSQL" });
        db.SaveChanges();
        return db;
    }

    private static VacancyService CreateService(DataBaseContext db, int userId = 1, bool isAdmin = false)
    {
        var currentUser = new Mock<ICurrentUserService>();
        currentUser.SetupGet(x => x.UserId).Returns(userId);
        currentUser.SetupGet(x => x.IsAdmin).Returns(isAdmin);

        var activityLog = new Mock<IActivityLogService>();
        return new VacancyService(db, currentUser.Object, activityLog.Object);
    }

    [Fact]
    public async Task CreateVacancyAsync_InvalidSalaryRange_ReturnsFailure()
    {
        await using var db = CreateInMemoryDb();
        var service = CreateService(db);

        var request = new CreateVacancyRequest(
            Title: "Backend .NET",
            Description: null,
            VacancyStatusId: (int)VacancyStatusEnum.Active,
            CityId: null,
            SourceId: (int)SourceEnum.Manual,
            SalaryFrom: 200_000,
            SalaryTo: 100_000,
            ExperienceYears: 2,
            EducationId: null,
            Skills: []);

        var (success, error, id) = await service.CreateVacancyAsync(request);

        Assert.False(success);
        Assert.NotNull(error);
        Assert.Null(id);
    }

    [Fact]
    public async Task CreateVacancyAsync_DuplicateSkills_DeduplicatesSkills()
    {
        await using var db = CreateInMemoryDb();
        var service = CreateService(db);

        var request = new CreateVacancyRequest(
            Title: "Backend .NET",
            Description: "Описание",
            VacancyStatusId: (int)VacancyStatusEnum.Active,
            CityId: null,
            SourceId: (int)SourceEnum.Manual,
            SalaryFrom: 120_000,
            SalaryTo: 180_000,
            ExperienceYears: 2,
            EducationId: null,
            Skills: [new VacancySkillRequest(1, true), new VacancySkillRequest(1, false), new VacancySkillRequest(2, false)]);

        var (success, error, id) = await service.CreateVacancyAsync(request);

        Assert.True(success, error);
        Assert.NotNull(id);

        var savedSkills = await db.VacancySkills.Where(vs => vs.VacancyId == id.Value).ToListAsync();
        Assert.Equal(2, savedSkills.Count);
    }

    [Fact]
    public async Task GetVacanciesAsync_HrSeesOnlyOwn_AdminSeesAll()
    {
        await using var db = CreateInMemoryDb();
        db.Vacancies.AddRange(
            new Vacancy { Id = 1, OwnerId = 1, Title = "Моя", VacancyStatusId = (int)VacancyStatusEnum.Active, SourceId = (int)SourceEnum.Manual },
            new Vacancy { Id = 2, OwnerId = 2, Title = "Чужая", VacancyStatusId = (int)VacancyStatusEnum.Active, SourceId = (int)SourceEnum.Manual });
        await db.SaveChangesAsync();

        var hrService = CreateService(db, userId: 1, isAdmin: false);
        var hrResult = await hrService.GetVacanciesAsync(new VacancyFilter());
        Assert.Single(hrResult.Items);
        Assert.Equal("Моя", hrResult.Items[0].Title);

        var adminService = CreateService(db, userId: 99, isAdmin: true);
        var adminResult = await adminService.GetVacanciesAsync(new VacancyFilter());
        Assert.Equal(2, adminResult.Items.Count);
    }

    [Fact]
    public async Task UpdateVacancyAsync_ForeignVacancy_ReturnsForbiddenError()
    {
        await using var db = CreateInMemoryDb();
        db.Vacancies.Add(new Vacancy { Id = 1, OwnerId = 2, Title = "Чужая", VacancyStatusId = (int)VacancyStatusEnum.Active, SourceId = (int)SourceEnum.Manual });
        await db.SaveChangesAsync();

        var hrService = CreateService(db, userId: 1, isAdmin: false);
        var (success, error) = await hrService.UpdateVacancyAsync(1, new UpdateVacancyRequest(
            "Новое название", null, (int)VacancyStatusEnum.Active, null, (int)SourceEnum.Manual, null, null, null, null, []));

        Assert.False(success);
        Assert.NotNull(error);
    }
}
