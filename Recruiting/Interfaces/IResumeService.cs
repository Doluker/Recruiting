using Recruiting.Shared.DTOs;

namespace Recruiting.Interfaces
{
    public interface IResumeService
    {
        Task<UploadResumeResponse> UploadResumeAsync(IFormFile file, int? vacancyId, CancellationToken ct = default);
        Task<UploadResumeResponse> RetryParseAsync(int resumeFileId, CancellationToken ct = default);
        Task<ResumeFileDTO?> GetByIdAsync(int id, CancellationToken ct = default);
        Task<(Stream stream, string contentType, string fileName)> DownloadResumeFileAsync(int id, CancellationToken ct = default);
        Task<ResumeQueueStatsDTO> GetQueueStatsAsync(CancellationToken ct = default);
    }
}
