namespace Recruiting.Options;

public class HhOptions
{
    public const string SectionName = "Hh";

    public string ClientId { get; set; } = string.Empty;
    public string ClientSecret { get; set; } = string.Empty;
    public string RedirectUri { get; set; } = "https://localhost:7061/api/hh/oauth/callback";
}
