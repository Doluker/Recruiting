namespace Recruiting.Interfaces
{
    public interface IStorageService
    {
        Task<string> UploadAsync(Stream stream, string fileName, string contentType, CancellationToken ct = default);
        Task<Stream> DownloadAsync(string objectKey, CancellationToken ct = default);
        Task DeleteAsync(string objectKey, CancellationToken ct = default);
    }
}
