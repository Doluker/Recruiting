using Microsoft.EntityFrameworkCore;
using Moq;
using Recruiting.Interfaces;
using Recruiting.Models;
using Recruiting.Services;
using Recruiting.Shared.DTOs;
using Recruiting.Shared.Enums;

namespace Recruiting.Tests;

public class ApplicationServiceTests
{
    private static DataBaseContext CreateInMemoryDb()
    {
        var options = new DbContextOptionsBuilder<DataBaseContext>()
            .UseInMemoryDatabase($"AppTests_{Guid.NewGuid()}")
            .Options;

        var db = new DataBaseContext(options);
        db.Skills.AddRange(
            new Skill { Id = 1, Name = "C#" },
            new Skill { Id = 2, Name = "Docker" });
        db.SaveChanges();
        return db;
    }

    private static ApplicationService CreateService(DataBaseContext db, int userId = 1, bool isAdmin = false)
    {
        var currentUser = new Mock<ICurrentUserService>();
        currentUser.SetupGet(x => x.UserId).Returns(userId);
        currentUser.SetupGet(x => x.IsAdmin).Returns(isAdmin);

        var activityLog = new Mock<IActivityLogService>();
        return new ApplicationService(db, currentUser.Object, activityLog.Object);
    }

    [Fact]
    public async Task CreateApplicationAsync_ValidCandidateAndVacancy_CalculatesMatchScores()
    {
        await using var db = CreateInMemoryDb();
        var vacancy = new Vacancy
        {
            Id = 10,
            OwnerId = 1,
            Title = ".NET Dev",
            VacancyStatusId = (int)VacancyStatusEnum.Active,
            SourceId = (int)SourceEnum.Manual,
            ExperienceYears = 4,
            VacancySkills = [new VacancySkill { SkillId = 1, IsRequired = true }]
        };
        var candidate = new Candidate
        {
            Id = 20,
            OwnerId = 1,
            Surname = "Иванов",
            Name = "Иван",
            SourceId = (int)SourceEnum.Manual,
            ExperienceYears = 2,
            CandidateSkills = [new CandidateSkill { SkillId = 1 }]
        };
        db.Vacancies.Add(vacancy);
        db.Candidates.Add(candidate);
        await db.SaveChangesAsync();

        var service = CreateService(db, userId: 1);
        var (success, error, id) = await service.CreateApplicationAsync(new CreateApplicationRequest(10, 20));

        Assert.True(success, error);
        Assert.NotNull(id);

        var app = await db.Applications.FirstAsync(a => a.Id == id.Value);
        Assert.Equal(100m, app.SkillsScore);
        Assert.Equal(50m, app.ExperienceScore);
        Assert.Equal(100m, app.EducationScore);
        Assert.Equal(87.5m, app.Score);
    }

    [Fact]
    public async Task CreateApplicationAsync_DuplicateApplication_ReturnsFailure()
    {
        await using var db = CreateInMemoryDb();
        db.Vacancies.Add(new Vacancy { Id = 10, OwnerId = 1, Title = "V1", VacancyStatusId = 2, SourceId = 1 });
        db.Candidates.Add(new Candidate { Id = 20, OwnerId = 1, Name = "C1", SourceId = 1 });
        db.Applications.Add(new Application { VacancyId = 10, CandidateId = 20 });
        await db.SaveChangesAsync();

        var service = CreateService(db, userId: 1);
        var (success, error, _) = await service.CreateApplicationAsync(new CreateApplicationRequest(10, 20));

        Assert.False(success);
        Assert.NotNull(error);
    }

    [Fact]
    public async Task CreateApplicationAsync_ForeignVacancy_ReturnsFailure()
    {
        await using var db = CreateInMemoryDb();
        db.Vacancies.Add(new Vacancy { Id = 10, OwnerId = 99, Title = "Чужая", VacancyStatusId = 2, SourceId = 1 });
        db.Candidates.Add(new Candidate { Id = 20, OwnerId = 1, Name = "Свой", SourceId = 1 });
        await db.SaveChangesAsync();

        var service = CreateService(db, userId: 1, isAdmin: false);
        var (success, error, _) = await service.CreateApplicationAsync(new CreateApplicationRequest(10, 20));

        Assert.False(success);
        Assert.NotNull(error);
    }

    [Fact]
    public async Task GetApplicationsAsync_HrSeesOnlyOwnVacancyApplications()
    {
        await using var db = CreateInMemoryDb();
        db.Vacancies.AddRange(
            new Vacancy { Id = 1, OwnerId = 1, Title = "Моя", VacancyStatusId = 2, SourceId = 1 },
            new Vacancy { Id = 2, OwnerId = 2, Title = "Чужая", VacancyStatusId = 2, SourceId = 1 });
        db.Candidates.Add(new Candidate { Id = 1, OwnerId = 1, Surname = "Петров", Name = "Петр", SourceId = 1 });
        db.Applications.AddRange(
            new Application { Id = 1, VacancyId = 1, CandidateId = 1 },
            new Application { Id = 2, VacancyId = 2, CandidateId = 1 });
        await db.SaveChangesAsync();

        var hrService = CreateService(db, userId: 1, isAdmin: false);
        var result = await hrService.GetApplicationsAsync(new ApplicationFilter(null, null));

        Assert.Single(result.Items);
        Assert.Equal("Моя", result.Items[0].VacancyTitle);
    }
}
