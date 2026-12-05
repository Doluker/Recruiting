using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Moq;
using Recruiting.Interfaces;
using Recruiting.Models;
using Recruiting.Services;
using Recruiting.Shared.Enums;

namespace Recruiting.Tests;

public class ResumeServiceTests
{
    private static DataBaseContext CreateInMemoryDb()
    {
        var options = new DbContextOptionsBuilder<DataBaseContext>()
            .UseInMemoryDatabase($"ResumeTests_{Guid.NewGuid()}")
            .Options;

        var db = new DataBaseContext(options);
        db.ParseJobStatuses.AddRange(
            new ParseJobStatus { Id = (int)ParseJobStatusEnum.Pending, Name = "Ожидает" },
            new ParseJobStatus { Id = (int)ParseJobStatusEnum.Running, Name = "В работе" },
            new ParseJobStatus { Id = (int)ParseJobStatusEnum.Completed, Name = "Готово" },
            new ParseJobStatus { Id = (int)ParseJobStatusEnum.Failed, Name = "Ошибка" },
            new ParseJobStatus { Id = (int)ParseJobStatusEnum.NeedsManualReview, Name = "Требует ручной проверки" });
        db.SaveChanges();
        return db;
    }

    private static IFormFile CreateFormFile(string fileName, string contentType, string content)
    {
        var bytes = Encoding.UTF8.GetBytes(content);
        var stream = new MemoryStream(bytes);
        return new FormFile(stream, 0, bytes.Length, "file", fileName)
        {
            Headers = new HeaderDictionary(),
            ContentType = contentType
        };
    }

    private static ResumeService CreateService(
        DataBaseContext db,
        int userId = 1,
        bool isAdmin = false,
        Mock<IStorageService>? storageMock = null,
        Mock<IRabbitMqPublisher>? rabbitMock = null)
    {
        var currentUser = new Mock<ICurrentUserService>();
        currentUser.SetupGet(x => x.UserId).Returns(userId);
        currentUser.SetupGet(x => x.IsAdmin).Returns(isAdmin);

        storageMock ??= new Mock<IStorageService>();
        storageMock
            .Setup(s => s.UploadAsync(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("resumes/test-key.pdf");

        rabbitMock ??= new Mock<IRabbitMqPublisher>();
        var activityLog = new Mock<IActivityLogService>();

        return new ResumeService(db, storageMock.Object, currentUser.Object, rabbitMock.Object, activityLog.Object);
    }

    [Fact]
    public async Task UploadResumeAsync_EmptyFile_ThrowsArgumentException()
    {
        await using var db = CreateInMemoryDb();
        var service = CreateService(db);
        var emptyFile = CreateFormFile("empty.pdf", "application/pdf", "");

        await Assert.ThrowsAsync<ArgumentException>(() => service.UploadResumeAsync(emptyFile, null));
    }

    [Fact]
    public async Task UploadResumeAsync_DocxFile_SavesWithDocxContentType()
    {
        await using var db = CreateInMemoryDb();
        var storageMock = new Mock<IStorageService>();
        var rabbitMock = new Mock<IRabbitMqPublisher>();
        var service = CreateService(db, userId: 1, storageMock: storageMock, rabbitMock: rabbitMock);

        var docxFile = CreateFormFile(
            "resume.docx",
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            "fake docx content");

        var result = await service.UploadResumeAsync(docxFile, null);

        Assert.False(result.IsDuplicate);
        var saved = await db.ResumeFiles.FirstAsync(r => r.Id == result.ResumeFileId);
        Assert.Equal((int)ResumeContentTypeEnum.Docx, saved.ContentTypeId);
    }

    [Fact]
    public async Task UploadResumeAsync_UnsupportedFile_ThrowsArgumentException()
    {
        await using var db = CreateInMemoryDb();
        var service = CreateService(db);
        var txtFile = CreateFormFile("resume.txt", "text/plain", "plain text");

        await Assert.ThrowsAsync<ArgumentException>(() => service.UploadResumeAsync(txtFile, null));
    }

    [Fact]
    public async Task UploadResumeAsync_ForeignVacancy_ThrowsUnauthorizedAccessException()
    {
        await using var db = CreateInMemoryDb();
        db.Vacancies.Add(new Vacancy { Id = 10, OwnerId = 99, Title = "Чужая вакансия", VacancyStatusId = 1, SourceId = 1 });
        await db.SaveChangesAsync();

        var service = CreateService(db, userId: 1, isAdmin: false);
        var pdf = CreateFormFile("cv.pdf", "application/pdf", "%PDF-1.4 test");

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.UploadResumeAsync(pdf, vacancyId: 10));
    }

    [Fact]
    public async Task UploadResumeAsync_NonExistentVacancy_ThrowsKeyNotFoundException()
    {
        await using var db = CreateInMemoryDb();
        var service = CreateService(db, userId: 1);
        var pdf = CreateFormFile("cv.pdf", "application/pdf", "%PDF-1.4 test");

        await Assert.ThrowsAsync<KeyNotFoundException>(() => service.UploadResumeAsync(pdf, vacancyId: 999));
    }

    [Fact]
    public async Task UploadResumeAsync_ValidPdf_SavesAndPublishesParseJob()
    {
        await using var db = CreateInMemoryDb();
        var storageMock = new Mock<IStorageService>();
        var rabbitMock = new Mock<IRabbitMqPublisher>();
        var service = CreateService(db, userId: 1, storageMock: storageMock, rabbitMock: rabbitMock);

        var pdf = CreateFormFile("cv.pdf", "application/pdf", "%PDF-1.4 valid content");
        var result = await service.UploadResumeAsync(pdf, null);

        Assert.False(result.IsDuplicate);
        Assert.Equal("Ожидает", result.ParseJobStatus);
        Assert.NotNull(result.ParseJobId);

        storageMock.Verify(s => s.UploadAsync(It.IsAny<Stream>(), "cv.pdf", "application/pdf", It.IsAny<CancellationToken>()), Times.Once);
        rabbitMock.Verify(r => r.PublishParseJobAsync(result.ParseJobId!.Value, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UploadResumeAsync_DuplicateFailedPdf_RequeuesExistingParseJob()
    {
        await using var db = CreateInMemoryDb();
        var storageMock = new Mock<IStorageService>();
        var rabbitMock = new Mock<IRabbitMqPublisher>();
        var service = CreateService(db, userId: 1, storageMock: storageMock, rabbitMock: rabbitMock);

        var pdf1 = CreateFormFile("cv.pdf", "application/pdf", "%PDF-1.4 same content");
        var first = await service.UploadResumeAsync(pdf1, null);

        // Имитируем падение воркера (например, без VPN)
        var job = await db.ParseJobs.FirstAsync(j => j.Id == first.ParseJobId);
        job.ParseJobStatusId = (int)ParseJobStatusEnum.Failed;
        job.Attempts = 3;
        job.Error = "Timeout";
        await db.SaveChangesAsync();

        var pdf2 = CreateFormFile("cv.pdf", "application/pdf", "%PDF-1.4 same content");
        var second = await service.UploadResumeAsync(pdf2, null);

        Assert.False(second.IsDuplicate);
        Assert.Equal(first.ResumeFileId, second.ResumeFileId);
        Assert.Equal("Ожидает", second.ParseJobStatus);

        var updatedJob = await db.ParseJobs.FirstAsync(j => j.Id == first.ParseJobId);
        Assert.Equal((int)ParseJobStatusEnum.Pending, updatedJob.ParseJobStatusId);
        Assert.Equal(0, updatedJob.Attempts);
        Assert.Null(updatedJob.Error);

        // В S3 повторно не загружался, в RabbitMQ отправлен 2 раза
        storageMock.Verify(s => s.UploadAsync(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
        rabbitMock.Verify(r => r.PublishParseJobAsync(job.Id, It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public async Task RetryParseAsync_CompletedJob_ThrowsArgumentException()
    {
        await using var db = CreateInMemoryDb();
        var service = CreateService(db, userId: 1);

        var pdf = CreateFormFile("cv.pdf", "application/pdf", "%PDF-1.4 completed");
        var uploaded = await service.UploadResumeAsync(pdf, null);

        var job = await db.ParseJobs.FirstAsync(j => j.Id == uploaded.ParseJobId);
        job.ParseJobStatusId = (int)ParseJobStatusEnum.Completed;
        await db.SaveChangesAsync();

        await Assert.ThrowsAsync<ArgumentException>(() => service.RetryParseAsync(uploaded.ResumeFileId));
    }
}
