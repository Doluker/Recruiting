using System;
using System.Collections.Generic;
using System.Text;

namespace Recruiting.Shared.DTOs
{
    public record ResumeFileDTO(
    int Id,
    int OwnerId,
    int? CandidateId,
    string OriginalFileName,
    int ContentTypeId,
    string ContentTypeName,
    long FileSize,
    string FileHash,
    DateTime UploadedAt,
    DateTime? ProcessedAt,
    string? ExtractedText,
    int? ParseJobId,
    string? ParseJobStatusName);

    /// <summary>Ответ на загрузку файла.</summary>
    public record UploadResumeResponse(
        int ResumeFileId,
        bool IsDuplicate,
        int? ParseJobId,
        string? ParseJobStatus,
        string Message);

    public record ResumeQueueStatsDTO(
        int TotalFiles,
        int InQueueCount,
        int CompletedCount,
        int RecentErrorsCount10Min);

    public record ParseJobMessage(int ParseJobId);
}
