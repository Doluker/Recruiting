using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Recruiting.Background;
using Recruiting.Interfaces;
using Recruiting.Models;
using Recruiting.Options;
using Recruiting.Shared.DTOs;
using Recruiting.Shared.Enums;

namespace Recruiting.Tests;

public class ResumeParsingWorkerTests
{
    private static ServiceProvider BuildServiceProvider(
        string dbName,
        IStorageService storage,
        IPdfTextExtractor extractor,
        INlpService nlp)
    {
        var services = new ServiceCollection();
        services.AddDbContext<DataBaseContext>(opt =>
            opt.UseInMemoryDatabase(dbName)
               .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)));
        services.AddSingleton(storage);
        services.AddSingleton(extractor);
        services.AddSingleton(nlp);
        return services.BuildServiceProvider();
    }

    private static ResumeParsingWorker CreateWorker(IServiceProvider sp) =>
        new(sp, NullLogger<ResumeParsingWorker>.Instance, Microsoft.Extensions.Options.Options.Create(new RabbitMqOptions()));

    [Fact]
    public async Task ProcessJobAsync_ValidPdfWithVacancy_CreatesCandidateWithNormalizedSkillsAndApplication()
    {
        var dbName = $"WorkerTests_{Guid.NewGuid()}";
        var storage = new Mock<IStorageService>();
        storage.Setup(s => s.DownloadAsync("resumes/cv.pdf", It.IsAny<CancellationToken>()))
               .ReturnsAsync(() => new MemoryStream(Encoding.UTF8.GetBytes("%PDF-1.4")));
        storage.Setup(s => s.UploadAsync(It.IsAny<Stream>(), "parsed_1.json", "application/json", It.IsAny<CancellationToken>()))
               .ReturnsAsync("resumes/parsed_1.json");

        var extractor = new Mock<IPdfTextExtractor>();
        extractor.Setup(e => e.ExtractTextAsync(It.IsAny<Stream>(), It.IsAny<CancellationToken>()))
                 .ReturnsAsync("Иванов Иван\nC#, PostgreSQL");

        var nlp = new Mock<INlpService>();
        nlp.Setup(n => n.ParseResumeAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
           .ReturnsAsync(new NlpParseResult
           {
               RawJson = "{\"ok\":true}",
               Response = new NlpResumeResponse
               {
                   AnonymizedText = "[ФИО]\nC#, PostgreSQL",
                   PiiVault = new NlpPiiVault
                   {
                       FirstName = "Иван",
                       LastName = "Иванов",
                       Contacts = new NlpContactsVault
                       {
                           Emails = ["ivanov@test.ru"],
                           Phones = ["+79991234567"]
                       }
                   },
                   CandidateProfile = new NlpCandidateProfile
                   {
                       TargetPosition = "Backend Developer",
                       TotalExperienceYears = 4,
                       Logistics = new NlpLogistics { CurrentCity = "Москва" },
                       Skills = new NlpSkills { Languages = ["csharp"], DatabasesAndBrokers = ["postgres"] }
                   }
               }
           });

        await using var sp = BuildServiceProvider(dbName, storage.Object, extractor.Object, nlp.Object);
        using (var seedScope = sp.CreateScope())
        {
            var db = seedScope.ServiceProvider.GetRequiredService<DataBaseContext>();
            var skillCSharp = new Skill { Id = 1, Name = "C#" };
            var skillPg = new Skill { Id = 2, Name = "PostgreSQL" };
            db.Skills.AddRange(skillCSharp, skillPg);
            db.Vacancies.Add(new Vacancy
            {
                Id = 10,
                OwnerId = 1,
                Title = ".NET Backend",
                VacancyStatusId = (int)VacancyStatusEnum.Active,
                SourceId = (int)SourceEnum.Manual,
                ExperienceYears = 3,
                VacancySkills =
                [
                    new VacancySkill { SkillId = 1, IsRequired = true },
                    new VacancySkill { SkillId = 2, IsRequired = false }
                ]
            });
            db.ParseJobs.Add(new ParseJob
            {
                Id = 100,
                VacancyId = 10,
                ParseJobStatusId = (int)ParseJobStatusEnum.Pending,
                ResumeFile = new ResumeFile
                {
                    Id = 1,
                    OwnerId = 1,
                    OriginalFileName = "cv.pdf",
                    ContentTypeId = (int)ResumeContentTypeEnum.Pdf,
                    FileHash = "hash",
                    ObjectKey = "resumes/cv.pdf"
                }
            });
            await db.SaveChangesAsync();
        }

        var worker = CreateWorker(sp);
        var ack = await worker.ProcessJobAsync(100, CancellationToken.None);

        Assert.True(ack);

        using var checkScope = sp.CreateScope();
        var checkDb = checkScope.ServiceProvider.GetRequiredService<DataBaseContext>();

        var job = await checkDb.ParseJobs.Include(j => j.ResumeFile).FirstAsync(j => j.Id == 100);
        Assert.Equal((int)ParseJobStatusEnum.Completed, job.ParseJobStatusId);
        Assert.Equal("[ФИО]\nC#, PostgreSQL", job.ResumeFile.ExtractedText);
        Assert.Equal("resumes/parsed_1.json", job.ResumeFile.ParsedJsonKey);
        Assert.NotNull(job.ResumeFile.CandidateId);

        var cand = await checkDb.Candidates
            .Include(c => c.CandidateSkills).ThenInclude(cs => cs.Skill)
            .FirstAsync(c => c.Id == job.ResumeFile.CandidateId);
        Assert.Equal("Иванов", cand.Surname);
        Assert.Contains(cand.CandidateSkills, cs => cs.Skill.Name == "C#");
        Assert.Contains(cand.CandidateSkills, cs => cs.Skill.Name == "PostgreSQL");

        var app = await checkDb.Applications.FirstOrDefaultAsync(a => a.VacancyId == 10 && a.CandidateId == cand.Id);
        Assert.NotNull(app);
        Assert.Equal(100m, app.Score);
    }

    [Fact]
    public async Task ProcessJobAsync_EmptyExtractedText_MarksNeedsManualReviewWithoutCallingNlp()
    {
        var dbName = $"WorkerEmpty_{Guid.NewGuid()}";
        var storage = new Mock<IStorageService>();
        storage.Setup(s => s.DownloadAsync("resumes/scan.pdf", It.IsAny<CancellationToken>()))
               .ReturnsAsync(() => new MemoryStream([1, 2, 3]));

        var extractor = new Mock<IPdfTextExtractor>();
        extractor.Setup(e => e.ExtractTextAsync(It.IsAny<Stream>(), It.IsAny<CancellationToken>()))
                 .ReturnsAsync("   ");

        var nlp = new Mock<INlpService>();

        await using var sp = BuildServiceProvider(dbName, storage.Object, extractor.Object, nlp.Object);
        using (var seedScope = sp.CreateScope())
        {
            var db = seedScope.ServiceProvider.GetRequiredService<DataBaseContext>();
            db.ParseJobs.Add(new ParseJob
            {
                Id = 101,
                ParseJobStatusId = (int)ParseJobStatusEnum.Pending,
                ResumeFile = new ResumeFile
                {
                    Id = 2,
                    OwnerId = 1,
                    OriginalFileName = "scan.pdf",
                    ContentTypeId = (int)ResumeContentTypeEnum.Pdf,
                    FileHash = "hash2",
                    ObjectKey = "resumes/scan.pdf"
                }
            });
            await db.SaveChangesAsync();
        }

        var worker = CreateWorker(sp);
        var ack = await worker.ProcessJobAsync(101, CancellationToken.None);

        Assert.True(ack);
        nlp.Verify(n => n.ParseResumeAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);

        using var checkScope = sp.CreateScope();
        var checkDb = checkScope.ServiceProvider.GetRequiredService<DataBaseContext>();
        var job = await checkDb.ParseJobs.FirstAsync(j => j.Id == 101);
        Assert.Equal((int)ParseJobStatusEnum.NeedsManualReview, job.ParseJobStatusId);
    }

    [Fact]
    public async Task ProcessJobAsync_NlpFailsFirstAttempt_ReturnsFalseAndRequeuesAsPending()
    {
        var dbName = $"WorkerRetry_{Guid.NewGuid()}";
        var storage = new Mock<IStorageService>();
        storage.Setup(s => s.DownloadAsync("resumes/cv.pdf", It.IsAny<CancellationToken>()))
               .ReturnsAsync(() => new MemoryStream([1, 2, 3]));

        var extractor = new Mock<IPdfTextExtractor>();
        extractor.Setup(e => e.ExtractTextAsync(It.IsAny<Stream>(), It.IsAny<CancellationToken>()))
                 .ReturnsAsync("Резюме");

        var nlp = new Mock<INlpService>();
        nlp.Setup(n => n.ParseResumeAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
           .ThrowsAsync(new HttpRequestException("NLP timeout"));

        await using var sp = BuildServiceProvider(dbName, storage.Object, extractor.Object, nlp.Object);
        using (var seedScope = sp.CreateScope())
        {
            var db = seedScope.ServiceProvider.GetRequiredService<DataBaseContext>();
            db.ParseJobs.Add(new ParseJob
            {
                Id = 102,
                Attempts = 0,
                ParseJobStatusId = (int)ParseJobStatusEnum.Pending,
                ResumeFile = new ResumeFile
                {
                    Id = 3,
                    OwnerId = 1,
                    OriginalFileName = "cv.pdf",
                    ContentTypeId = (int)ResumeContentTypeEnum.Pdf,
                    FileHash = "hash3",
                    ObjectKey = "resumes/cv.pdf"
                }
            });
            await db.SaveChangesAsync();
        }

        var worker = CreateWorker(sp);
        var ack = await worker.ProcessJobAsync(102, CancellationToken.None);

        Assert.False(ack);

        using var checkScope = sp.CreateScope();
        var checkDb = checkScope.ServiceProvider.GetRequiredService<DataBaseContext>();
        var job = await checkDb.ParseJobs.FirstAsync(j => j.Id == 102);
        Assert.Equal((int)ParseJobStatusEnum.Pending, job.ParseJobStatusId);
        Assert.Equal(1, job.Attempts);
        Assert.Contains("NLP timeout", job.Error);
    }

    [Fact]
    public async Task ProcessJobAsync_NlpFailsThirdAttempt_MarksFailedAndAcks()
    {
        var dbName = $"WorkerFail_{Guid.NewGuid()}";
        var storage = new Mock<IStorageService>();
        storage.Setup(s => s.DownloadAsync("resumes/cv.pdf", It.IsAny<CancellationToken>()))
               .ReturnsAsync(() => new MemoryStream([1, 2, 3]));

        var extractor = new Mock<IPdfTextExtractor>();
        extractor.Setup(e => e.ExtractTextAsync(It.IsAny<Stream>(), It.IsAny<CancellationToken>()))
                 .ReturnsAsync("Резюме");

        var nlp = new Mock<INlpService>();
        nlp.Setup(n => n.ParseResumeAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
           .ThrowsAsync(new HttpRequestException("VPN off"));

        await using var sp = BuildServiceProvider(dbName, storage.Object, extractor.Object, nlp.Object);
        using (var seedScope = sp.CreateScope())
        {
            var db = seedScope.ServiceProvider.GetRequiredService<DataBaseContext>();
            db.ParseJobs.Add(new ParseJob
            {
                Id = 103,
                Attempts = 2,
                ParseJobStatusId = (int)ParseJobStatusEnum.Pending,
                ResumeFile = new ResumeFile
                {
                    Id = 4,
                    OwnerId = 1,
                    OriginalFileName = "cv.pdf",
                    ContentTypeId = (int)ResumeContentTypeEnum.Pdf,
                    FileHash = "hash4",
                    ObjectKey = "resumes/cv.pdf"
                }
            });
            await db.SaveChangesAsync();
        }

        var worker = CreateWorker(sp);
        var ack = await worker.ProcessJobAsync(103, CancellationToken.None);

        Assert.True(ack);

        using var checkScope = sp.CreateScope();
        var checkDb = checkScope.ServiceProvider.GetRequiredService<DataBaseContext>();
        var job = await checkDb.ParseJobs.FirstAsync(j => j.Id == 103);
        Assert.Equal((int)ParseJobStatusEnum.Failed, job.ParseJobStatusId);
        Assert.Equal(3, job.Attempts);
        Assert.NotNull(job.FinishedAt);
    }
}
