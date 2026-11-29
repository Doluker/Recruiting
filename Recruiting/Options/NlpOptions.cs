namespace Recruiting.Options
{
    public class NlpOptions
    {
        public const string SectionName = "NlpService";
        public string BaseUrl { get; set; } = "http://localhost:8000";
        public int TimeoutSeconds { get; set; } = 90;
    }
}
