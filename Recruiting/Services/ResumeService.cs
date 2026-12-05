using System.Security.Cryptography;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Recruiting.Interfaces;
using Recruiting.Models;
using Recruiting.Shared.DTOs;
using Recruiting.Shared.Enums;

namespace Recruiting.Services;

public class ResumeService : IResumeService
{
    private readonly DataBaseContext _db;
    private readonly IStorageService _storage;
    private readonly ICurrentUserService _currentUser;
    private readonly IRabbitMqPublisher _rabbitMq;
    private readonly IActivityLogService _activityLog;

    public ResumeService(DataBaseContext db, IStorageService storage, ICurrentUserService currentUser, IRabbitMqPublisher rabbitMq, IActivityLogService activityLog)
    {
        _db = db;
        _storage = storage;
        _currentUser = currentUser;
        _rabbitMq = rabbitMq;
        _activityLog = activityLog;
    }

    public async Task<UploadResumeResponse> UploadResumeAsync(IFormFile file, int? vacancyId, CancellationToken ct = default)
    {
        if (file is null || file.Length == 0)
            throw new ArgumentException("Файл не выбран или пуст");

        var ownerId = _currentUser.UserId ?? throw new UnauthorizedAccessException("Пользователь не авторизован");

        var (contentType, contentTypeId) = ResolveResumeContentType(file);

        if (vacancyId.HasValue)
        {
            var vacancy = await _db.Vacancies
                .AsNoTracking()
                .Where(v => v.Id == vacancyId.Value)
                .Select(v => new { v.Id, v.OwnerId })
                .FirstOrDefaultAsync(ct);

            if (vacancy is null)
                throw new KeyNotFoundException("Вакансия не найдена");

            if (!_currentUser.IsAdmin && vacancy.OwnerId != ownerId)
                throw new UnauthorizedAccessException("Нет доступа к указанной вакансии");
        }

        // 1. Вычисляем SHA-256 хеш файла для дедупликации
        string hash;
        await using (var stream = file.OpenReadStream())
        {
            var hashBytes = await SHA256.HashDataAsync(stream, ct);
            hash = Convert.ToHexString(hashBytes).ToLowerInvariant();
        }

        // 2. Проверяем дубликат у текущего рекрутера
        var existing = await _db.ResumeFiles
            .Include(r => r.ParseJob)
                .ThenInclude(pj => pj!.ParseJobStatus)
            .FirstOrDefaultAsync(r => r.OwnerId == ownerId && r.FileHash == hash, ct);

        if (existing is not null)
        {
            if (existing.ParseJob is not null &&
                existing.ParseJob.ParseJobStatusId is (int)ParseJobStatusEnum.Failed or (int)ParseJobStatusEnum.NeedsManualReview)
            {
                return await RequeueParseJobAsync(existing.ParseJob, vacancyId, ownerId, existing.OriginalFileName, ct);
            }

            return new UploadResumeResponse(
                ResumeFileId: existing.Id,
                IsDuplicate: true,
                ParseJobId: existing.ParseJob?.Id,
                ParseJobStatus: existing.ParseJob?.ParseJobStatus.Name ?? "В обработке",
                Message: "Данный файл резюме уже был загружен ранее."
            );
        }

        // 3. Загружаем файл в S3-хранилище (Garage)
        string objectKey;
        await using (var stream = file.OpenReadStream())
        {
            objectKey = await _storage.UploadAsync(stream, file.FileName, contentType, ct);
        }

        // 4. Записываем в БД файл и задачу ParseJob за один SaveChangesAsync
        var safeFileName = Path.GetFileName(file.FileName);
        if (safeFileName.Length > 200) safeFileName = safeFileName[..200];

        var resumeFile = new ResumeFile
        {
            OwnerId = ownerId,
            OriginalFileName = safeFileName,
            ContentTypeId = (int)contentTypeId,
            FileHash = hash,
            FileSize = file.Length,
            ObjectKey = objectKey,
            UploadedAt = DateTime.UtcNow
        };

        var parseJob = new ParseJob
        {
            VacancyId = vacancyId,
            ResumeFile = resumeFile,
            ParseJobStatusId = (int)ParseJobStatusEnum.Pending,
            Attempts = 0,
            CreatedAt = DateTime.UtcNow
        };

        _db.ParseJobs.Add(parseJob);

        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch
        {
            await TryDeleteFromStorageAsync(objectKey);
            throw;
        }

        await PublishOrFailAsync(parseJob, ct);

        await _activityLog.LogAsync("Загрузка резюме", "ResumeFile", resumeFile.Id, resumeFile.OriginalFileName, ownerId, ct);

        return new UploadResumeResponse(
            ResumeFileId: resumeFile.Id,
            IsDuplicate: false,
            ParseJobId: parseJob.Id,
            ParseJobStatus: "Ожидает",
            Message: "Файл успешно загружен и поставлен в очередь на обработку."
        );
    }

    public async Task<UploadResumeResponse> RetryParseAsync(int resumeFileId, CancellationToken ct = default)
    {
        var userId = _currentUser.UserId ?? throw new UnauthorizedAccessException("Пользователь не авторизован");

        var resumeFile = await _db.ResumeFiles
            .Include(r => r.ParseJob)
            .FirstOrDefaultAsync(r => r.Id == resumeFileId && (_currentUser.IsAdmin || r.OwnerId == userId), ct);

        if (resumeFile is null || resumeFile.ParseJob is null)
            throw new KeyNotFoundException("Файл резюме или задача разбора не найдены");

        if (resumeFile.ParseJob.ParseJobStatusId is not ((int)ParseJobStatusEnum.Failed or (int)ParseJobStatusEnum.NeedsManualReview))
            throw new ArgumentException("Повторный запуск доступен только для задач со статусом ошибки или ручной проверки");

        return await RequeueParseJobAsync(resumeFile.ParseJob, vacancyId: null, userId, resumeFile.OriginalFileName, ct);
    }

    private async Task<UploadResumeResponse> RequeueParseJobAsync(
        ParseJob parseJob,
        int? vacancyId,
        int userId,
        string fileName,
        CancellationToken ct)
    {
        if (vacancyId.HasValue)
            parseJob.VacancyId = vacancyId.Value;

        parseJob.ParseJobStatusId = (int)ParseJobStatusEnum.Pending;
        parseJob.Attempts = 0;
        parseJob.Error = null;
        parseJob.StartedAt = null;
        parseJob.FinishedAt = null;
        parseJob.CreatedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync(ct);
        await PublishOrFailAsync(parseJob, ct);
        await _activityLog.LogAsync("Повторный разбор резюме", "ResumeFile", parseJob.ResumeFileId, fileName, userId, ct);

        return new UploadResumeResponse(
            ResumeFileId: parseJob.ResumeFileId,
            IsDuplicate: false,
            ParseJobId: parseJob.Id,
            ParseJobStatus: "Ожидает",
            Message: "Резюме повторно отправлено в очередь на обработку."
        );
    }

    private async Task PublishOrFailAsync(ParseJob parseJob, CancellationToken ct)
    {
        try
        {
            await _rabbitMq.PublishParseJobAsync(parseJob.Id, ct);
        }
        catch
        {
            parseJob.ParseJobStatusId = (int)ParseJobStatusEnum.Failed;
            parseJob.Error = "Не удалось отправить задачу в очередь обработки";
            parseJob.FinishedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync(CancellationToken.None);
            throw;
        }
    }

    public async Task<ResumeFileDTO?> GetByIdAsync(int id, CancellationToken ct = default)
    {
        var userId = _currentUser.UserId ?? throw new UnauthorizedAccessException("Пользователь не авторизован");

        var file = await _db.ResumeFiles
            .AsNoTracking()
            .Include(r => r.ContentType)
            .Include(r => r.ParseJob)
                .ThenInclude(pj => pj!.ParseJobStatus)
            .FirstOrDefaultAsync(r => r.Id == id && (_currentUser.IsAdmin || r.OwnerId == userId), ct);

        if (file is null) return null;

        return new ResumeFileDTO(
            file.Id,
            file.OwnerId,
            file.CandidateId,
            file.OriginalFileName,
            file.ContentTypeId,
            file.ContentType.Name,
            file.FileSize,
            file.FileHash,
            file.UploadedAt,
            file.ProcessedAt,
            file.ExtractedText,
            file.ParseJob?.Id,
            file.ParseJob?.ParseJobStatus.Name
        );
    }

    public async Task<(Stream stream, string contentType, string fileName)> DownloadResumeFileAsync(int id, CancellationToken ct = default)
    {
        var userId = _currentUser.UserId ?? throw new UnauthorizedAccessException("Пользователь не авторизован");

        var file = await _db.ResumeFiles
            .AsNoTracking()
            .Include(r => r.ContentType)
            .FirstOrDefaultAsync(r => r.Id == id && (_currentUser.IsAdmin || r.OwnerId == userId), ct);

        if (file is null) throw new KeyNotFoundException("Файл не найден");

        var stream = await _storage.DownloadAsync(file.ObjectKey, ct);
        return (stream, file.ContentType.Name, file.OriginalFileName);
    }

    public async Task<ResumeQueueStatsDTO> GetQueueStatsAsync(CancellationToken ct = default)
    {
        var userId = _currentUser.UserId ?? throw new UnauthorizedAccessException();
        var tenMinutesAgo = DateTime.UtcNow.AddMinutes(-10);

        var query = _db.ParseJobs
            .AsNoTracking()
            .Where(j => _currentUser.IsAdmin || j.ResumeFile.OwnerId == userId);

        var total = await _db.ResumeFiles
            .AsNoTracking()
            .CountAsync(r => _currentUser.IsAdmin || r.OwnerId == userId, ct);

        var inQueue = await query.CountAsync(j =>
            j.ParseJobStatusId == (int)ParseJobStatusEnum.Pending ||
            j.ParseJobStatusId == (int)ParseJobStatusEnum.Running, ct);

        var completed = await query.CountAsync(j =>
            j.ParseJobStatusId == (int)ParseJobStatusEnum.Completed, ct);

        var recentErrors = await query.CountAsync(j =>
            j.ParseJobStatusId == (int)ParseJobStatusEnum.Failed &&
            j.FinishedAt >= tenMinutesAgo, ct);

        return new ResumeQueueStatsDTO(total, inQueue, completed, recentErrors);
    }

    private static (string MimeType, ResumeContentTypeEnum ContentTypeId) ResolveResumeContentType(IFormFile file)
    {
        const string pdfMime = "application/pdf";
        const string docxMime = "application/vnd.openxmlformats-officedocument.wordprocessingml.document";

        var rawType = file.ContentType?.Trim().ToLowerInvariant();
        var isGenericMime = string.IsNullOrEmpty(rawType) || rawType == "application/octet-stream";
        var ext = Path.GetExtension(file.FileName);

        if (rawType == pdfMime || (isGenericMime && ext.Equals(".pdf", StringComparison.OrdinalIgnoreCase)))
            return (pdfMime, ResumeContentTypeEnum.Pdf);

        if (rawType == docxMime || (isGenericMime && ext.Equals(".docx", StringComparison.OrdinalIgnoreCase)))
            return (docxMime, ResumeContentTypeEnum.Docx);

        throw new ArgumentException("Поддерживаются только файлы в формате PDF или DOCX");
    }

    private async Task TryDeleteFromStorageAsync(string objectKey)
    {
        try
        {
            await _storage.DeleteAsync(objectKey, CancellationToken.None);
        }
        catch
        {
            // Не маскируем исходную ошибку БД, если удаление осиротевшего объекта не удалось
        }
    }
}
