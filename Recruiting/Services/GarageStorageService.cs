using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.Extensions.Options;
using Recruiting.Interfaces;
using Recruiting.Options;

namespace Recruiting.Services;

public class GarageStorageService : IStorageService
{
    private readonly IAmazonS3 _s3Client;
    private readonly StorageOptions _options;

    public GarageStorageService(IAmazonS3 s3Client, IOptions<StorageOptions> options)
    {
        _s3Client = s3Client;
        _options = options.Value;
    }

    public async Task<string> UploadAsync(Stream stream, string fileName, string contentType, CancellationToken ct = default)
    {
        var safeFileName = Path.GetFileName(fileName);
        if (string.IsNullOrWhiteSpace(safeFileName))
        {
            safeFileName = "file";
        }

        var objectKey = $"{DateTime.UtcNow:yyyy/MM}/{Guid.NewGuid()}_{safeFileName}";

        var request = new PutObjectRequest
        {
            BucketName = _options.BucketName,
            Key = objectKey,
            InputStream = stream,
            ContentType = string.IsNullOrWhiteSpace(contentType) ? "application/octet-stream" : contentType,
            AutoCloseStream = false,
            UseChunkEncoding = false
        };

        await _s3Client.PutObjectAsync(request, ct);
        return objectKey;
    }

    public async Task<Stream> DownloadAsync(string objectKey, CancellationToken ct = default)
    {
        using var response = await _s3Client.GetObjectAsync(_options.BucketName, objectKey, ct);
        var memoryStream = new MemoryStream();
        await response.ResponseStream.CopyToAsync(memoryStream, ct);
        memoryStream.Position = 0;
        return memoryStream;
    }

    public async Task DeleteAsync(string objectKey, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(objectKey))
        {
            return;
        }

        await _s3Client.DeleteObjectAsync(_options.BucketName, objectKey, ct);
    }
}
