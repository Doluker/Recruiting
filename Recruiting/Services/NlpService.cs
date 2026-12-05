using Recruiting.Interfaces;
using Recruiting.Shared.DTOs;
using System.Text.Json;

namespace Recruiting.Services
{
    public class NlpService : INlpService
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
            ArgumentException.ThrowIfNullOrWhiteSpace(rawText);

            using var response = await _httpClient.PostAsJsonAsync(
                "/api/v1/resume/parse",
                new { text = rawText },
                ct);

            var rawJson = await response.Content.ReadAsStringAsync(ct);

            if (!response.IsSuccessStatusCode)
            {
                throw new HttpRequestException(
                    $"NLP-сервис вернул ошибку {(int)response.StatusCode} ({response.ReasonPhrase}): {rawJson}",
                    null,
                    response.StatusCode);
            }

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
