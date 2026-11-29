using Amazon.S3;
using Amazon.S3.Model;
using Amazon.S3.Util;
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

    public async Task EnsureBucketExistsAsync(CancellationToken ct = default)
    {
        var exists = await AmazonS3Util.DoesS3BucketExistV2Async(_s3Client, _options.BucketName);
        if (!exists)
        {
            await _s3Client.PutBucketAsync(new PutBucketRequest
            {
                BucketName = _options.BucketName
            }, ct);
        }
    }

    public async Task<string> UploadAsync(Stream stream, string fileName, string contentType, long size, CancellationToken ct = default)
    {
        var objectKey = $"{DateTime.UtcNow:yyyy/MM}/{Guid.NewGuid()}_{fileName}";

        var request = new PutObjectRequest
        {
            BucketName = _options.BucketName,
            Key = objectKey,
            InputStream = stream,
            ContentType = contentType,
            AutoCloseStream = false,
            UseChunkEncoding = false
        };

        await _s3Client.PutObjectAsync(request, ct);
        return objectKey;
    }

    public async Task<Stream> DownloadAsync(string objectKey, CancellationToken ct = default)
    {
        var response = await _s3Client.GetObjectAsync(_options.BucketName, objectKey, ct);
        var memoryStream = new MemoryStream();
        await response.ResponseStream.CopyToAsync(memoryStream, ct);
        memoryStream.Position = 0;
        return memoryStream;
    }

    public async Task DeleteAsync(string objectKey, CancellationToken ct = default)
    {
        await _s3Client.DeleteObjectAsync(_options.BucketName, objectKey, ct);
    }
}
