namespace Recruiting.Options;

public class NlpOptions
{
    public const string SectionName = "NlpService";

    public string BaseUrl { get; set; } = string.Empty;
    public int TimeoutSeconds { get; set; } = 90;
}
