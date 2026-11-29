namespace Recruiting.Options;

public class StorageOptions
{
    public const string SectionName = "Storage";

    public string ServiceUrl { get; set; } = "http://localhost:3900";
    public string AccessKey { get; set; } = "GK000000000000000000000001";
    public string SecretKey { get; set; } = "0000000000000000000000000000000000000000000000000000000000000001";
    public string BucketName { get; set; } = "resumes";
    public string Region { get; set; } = "garage";
}
