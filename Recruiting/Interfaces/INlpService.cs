using Recruiting.Shared.DTOs;

namespace Recruiting.Interfaces
{
    public interface INlpService
    {
        Task<NlpParseResult> ParseResumeAsync(string rawText, CancellationToken ct = default);
    }
}
