using Recruiting.Interfaces;
using Recruiting.Shared.DTOs;
using System.Text.Json;

namespace Recruiting.Services
{
    public class NlpService:INlpService
    {
        private readonly HttpClient _httpClient;
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };
        public NlpService(HttpClient httpClient)
        {
            _httpClient = httpClient;
        }
        public async Task<NlpParseResult> ParseResumeAsync(string rawText, CancellationToken ct = default)
        {
            var response = await _httpClient.PostAsJsonAsync(
                "/api/v1/resume/parse",
                new { text = rawText },
                ct);
            response.EnsureSuccessStatusCode();
            var rawJson = await response.Content.ReadAsStringAsync(ct);
            var parsed = JsonSerializer.Deserialize<NlpResumeResponse>(rawJson, JsonOptions)
                ?? throw new InvalidOperationException("NLP-сервис вернул пустой ответ.");
            return new NlpParseResult
            {
                Response = parsed,
                RawJson = rawJson
            };
        }
    }
}
