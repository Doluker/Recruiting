using Recruiting.Client.Interfaces;
using Recruiting.Shared.DTOs;
using System.Net.Http.Json;

namespace Recruiting.Client.Services
{
    public class ApplicationServiceClient : IApplicationServiceClient
    {
        private readonly HttpClient _http;
        public ApplicationServiceClient(HttpClient http)
        {
            _http = http;
        }
        public async Task<PagedResult<ApplicationDTO>?> GetApplicationsAsync(ApplicationFilter filter)
        {
            var query = $"api/applications?page={filter.Page}&pageSize={filter.PageSize}";
            if (filter.VacancyId.HasValue) query += $"&vacancyId={filter.VacancyId.Value}";
            if (filter.CandidateId.HasValue) query += $"&candidateId={filter.CandidateId.Value}";
            return await _http.GetFromJsonAsync<PagedResult<ApplicationDTO>>(query);
        }
        public async Task<ApplicationDTO?> GetByIdAsync(int id)
        {
            return await _http.GetFromJsonAsync<ApplicationDTO>($"api/applications/{id}");
        }
        public async Task<(bool Success, string? Error, int? Id)> CreateApplicationAsync(CreateApplicationRequest request)
        {
            var response = await _http.PostAsJsonAsync("api/applications", request);
            if (response.IsSuccessStatusCode)
            {
                var res = await response.Content.ReadFromJsonAsync<OperationResult>();
                return (true, null, res?.EntityId);
            }

            try
            {
                var err = await response.Content.ReadFromJsonAsync<ApiError>();
                return (false, err?.Message ?? "Ошибка создания отклика", null);
            }
            catch
            {
                return (false, $"Ошибка создания отклика ({(int)response.StatusCode})", null);
            }
        }
        public async Task<(bool Success, string? Error)> DeleteApplicationAsync(int id)
        {
            var response = await _http.DeleteAsync($"api/applications/{id}");
            if (response.IsSuccessStatusCode)
                return (true, null);

            try
            {
                var err = await response.Content.ReadFromJsonAsync<ApiError>();
                return (false, err?.Message ?? "Ошибка удаления отклика");
            }
            catch
            {
                return (false, $"Ошибка удаления отклика ({(int)response.StatusCode})");
            }
        }
    }
}
