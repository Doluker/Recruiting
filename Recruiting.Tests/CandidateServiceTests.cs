using Microsoft.EntityFrameworkCore;
using Moq;
using Recruiting.Interfaces;
using Recruiting.Models;
using Recruiting.Services;
using Recruiting.Shared.DTOs;
using Recruiting.Shared.Enums;

namespace Recruiting.Tests;

public class CandidateServiceTests
{
    private static DataBaseContext CreateInMemoryDb()
    {
        var options = new DbContextOptionsBuilder<DataBaseContext>()
            .UseInMemoryDatabase($"CandTests_{Guid.NewGuid()}")
            .Options;

        var db = new DataBaseContext(options);
        db.Sources.Add(new Source { Id = (int)SourceEnum.Manual, Name = "Manual" });
        db.SaveChanges();
        return db;
    }

    private static CandidateService CreateService(
        DataBaseContext db,
        int userId = 1,
        bool isAdmin = false,
        Mock<IStorageService>? storageMock = null)
    {
        var currentUser = new Mock<ICurrentUserService>();
        currentUser.SetupGet(x => x.UserId).Returns(userId);
        currentUser.SetupGet(x => x.IsAdmin).Returns(isAdmin);

        storageMock ??= new Mock<IStorageService>();
        return new CandidateService(db, currentUser.Object, storageMock.Object);
    }

    [Fact]
    public async Task GetCandidatesAsync_HrSeesOnlyOwn_AdminSeesAll()
    {
        await using var db = CreateInMemoryDb();
        db.Candidates.AddRange(
            new Candidate { Id = 1, OwnerId = 1, Surname = "Свой", SourceId = (int)SourceEnum.Manual },
            new Candidate { Id = 2, OwnerId = 2, Surname = "Чужой", SourceId = (int)SourceEnum.Manual });
        await db.SaveChangesAsync();

        var hrService = CreateService(db, userId: 1, isAdmin: false);
        var hrResult = await hrService.GetCandidatesAsync(new CandidateFilter());
        Assert.Single(hrResult.Items);
        Assert.Equal("Свой", hrResult.Items[0].Surname);

        var adminService = CreateService(db, userId: 99, isAdmin: true);
        var adminResult = await adminService.GetCandidatesAsync(new CandidateFilter());
        Assert.Equal(2, adminResult.Items.Count);
    }

    [Fact]
    public async Task DeleteCandidateAsync_ForeignCandidate_ReturnsFailure()
    {
        await using var db = CreateInMemoryDb();
        db.Candidates.Add(new Candidate { Id = 1, OwnerId = 2, Surname = "Чужой", SourceId = (int)SourceEnum.Manual });
        await db.SaveChangesAsync();

        var hrService = CreateService(db, userId: 1, isAdmin: false);
        var (success, error) = await hrService.DeleteCandidateAsync(1);

        Assert.False(success);
        Assert.NotNull(error);
    }

    [Fact]
    public async Task DeleteCandidateAsync_OwnedCandidate_DeletesS3ObjectsAndCandidate()
    {
        await using var db = CreateInMemoryDb();
        var storageMock = new Mock<IStorageService>();
        db.Candidates.Add(new Candidate
        {
            Id = 1,
            OwnerId = 1,
            Surname = "Удаляемый",
            SourceId = (int)SourceEnum.Manual,
            ResumeFiles =
            [
                new ResumeFile
                {
                    Id = 10,
                    OwnerId = 1,
                    OriginalFileName = "cv.pdf",
                    ContentTypeId = 1,
                    FileHash = "abc",
                    ObjectKey = "resumes/cv.pdf",
                    ParsedJsonKey = "resumes/cv.json"
                }
            ]
        });
        await db.SaveChangesAsync();

        var service = CreateService(db, userId: 1, storageMock: storageMock);
        var (success, error) = await service.DeleteCandidateAsync(1);

        Assert.True(success, error);
        Assert.Empty(await db.Candidates.ToListAsync());
        Assert.Empty(await db.ResumeFiles.ToListAsync());
        storageMock.Verify(s => s.DeleteAsync("resumes/cv.pdf", It.IsAny<CancellationToken>()), Times.Once);
        storageMock.Verify(s => s.DeleteAsync("resumes/cv.json", It.IsAny<CancellationToken>()), Times.Once);
    }
}
