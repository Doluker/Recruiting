using Microsoft.AspNetCore.Components.Forms;
using Recruiting.Client.Interfaces;
using Recruiting.Shared.DTOs;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace Recruiting.Client.Services
{
    public class ResumeServiceClient : IResumeServiceClient
    {
        private const long MaxFileSizeBytes = 10 * 1024 * 1024;
        private readonly HttpClient _http;

        public ResumeServiceClient(HttpClient http)
        {
            _http = http;
        }

        public async Task<(UploadResumeResponse? Response, string? Error)> UploadResumeAsync(IBrowserFile file, int? vacancyId = null)
        {
            try
            {
                using var content = new MultipartFormDataContent();

                var fileContent = new StreamContent(file.OpenReadStream(maxAllowedSize: MaxFileSizeBytes));
                var fallbackMime = file.Name.EndsWith(".docx", StringComparison.OrdinalIgnoreCase)
                    ? "application/vnd.openxmlformats-officedocument.wordprocessingml.document"
                    : "application/pdf";
                var mediaType = string.IsNullOrWhiteSpace(file.ContentType) ? fallbackMime : file.ContentType;
                fileContent.Headers.ContentType = new MediaTypeHeaderValue(mediaType);
                content.Add(fileContent, "file", file.Name);

                var url = vacancyId.HasValue ? $"api/resumes/upload?vacancyId={vacancyId.Value}" : "api/resumes/upload";
                var response = await _http.PostAsync(url, content);
                return await ReadUploadResponseAsync(response, "Ошибка загрузки файла");
            }
            catch (Exception ex)
            {
                return (null, ex.Message);
            }
        }

        public async Task<(UploadResumeResponse? Response, string? Error)> RetryParseAsync(int resumeFileId)
        {
            try
            {
                var response = await _http.PostAsync($"api/resumes/{resumeFileId}/retry", null);
                return await ReadUploadResponseAsync(response, "Не удалось повторно отправить резюме");
            }
            catch (Exception ex)
            {
                return (null, ex.Message);
            }
        }

        public async Task<ResumeFileDTO?> GetByIdAsync(int id)
        {
            try
            {
                return await _http.GetFromJsonAsync<ResumeFileDTO>($"api/resumes/{id}");
            }
            catch
            {
                return null;
            }
        }

        public async Task<ResumeQueueStatsDTO?> GetQueueStatsAsync()
        {
            try
            {
                return await _http.GetFromJsonAsync<ResumeQueueStatsDTO>("api/resumes/stats");
            }
            catch
            {
                return null;
            }
        }

        private static async Task<(UploadResumeResponse? Response, string? Error)> ReadUploadResponseAsync(
            HttpResponseMessage response,
            string fallbackError)
        {
            if (response.IsSuccessStatusCode)
            {
                var result = await response.Content.ReadFromJsonAsync<UploadResumeResponse>();
                return (result, null);
            }

            try
            {
                var apiError = await response.Content.ReadFromJsonAsync<ApiError>();
                if (!string.IsNullOrWhiteSpace(apiError?.Message))
                    return (null, apiError.Message);
            }
            catch
            {
                // Ответ не в формате ApiError — читаем как текст
            }

            var errorText = await response.Content.ReadAsStringAsync();
            return (null, string.IsNullOrWhiteSpace(errorText) ? fallbackError : errorText);
        }
    }
}
