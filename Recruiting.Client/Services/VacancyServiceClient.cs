using Recruiting.Client.Interfaces;
using Recruiting.Shared.DTOs;
using System.Net.Http.Json;

namespace Recruiting.Client.Services
{
    public class VacancyServiceClient : IVacancyServiceClient
    {
        private readonly HttpClient _http;
        public VacancyServiceClient(HttpClient http)
        {
            _http = http;
        }

        public async Task<PagedResult<VacancyDTO>?> GetVacanciesAsync(VacancyFilter? filter = null)
        {
            filter ??= new VacancyFilter();
            var query = $"api/vacancies?search={Uri.EscapeDataString(filter.Search ?? "")}&page={filter.Page}&pageSize={filter.PageSize}";
            if (filter.OnlyActive.HasValue) query += $"&onlyActive={filter.OnlyActive.Value}";
            if (filter.StatusId.HasValue) query += $"&statusId={filter.StatusId.Value}";
            return await _http.GetFromJsonAsync<PagedResult<VacancyDTO>>(query);
        }

        public async Task<(bool Success, string? Error, int? Id)> CreateVacancyAsync(CreateVacancyRequest request)
        {
            try
            {
                var response = await _http.PostAsJsonAsync("api/vacancies", request);
                if (response.IsSuccessStatusCode)
                {
                    var res = await response.Content.ReadFromJsonAsync<OperationResult>();
                    return (true, null, res?.EntityId);
                }
                return (false, await ApiResponseHelper.ReadErrorMessageAsync(response, "Не удалось создать вакансию"), null);
            }
            catch (Exception ex)
            {
                return (false, ex.Message, null);
            }
        }

        public async Task<(bool Success, string? Error)> UpdateVacancyAsync(int id, UpdateVacancyRequest request)
        {
            try
            {
                var response = await _http.PutAsJsonAsync($"api/vacancies/{id}", request);
                if (response.IsSuccessStatusCode) return (true, null);
                return (false, await ApiResponseHelper.ReadErrorMessageAsync(response, "Не удалось обновить вакансию"));
            }
            catch (Exception ex)
            {
                return (false, ex.Message);
            }
        }

        public async Task<bool> DeleteVacancyAsync(int id)
        {
            try
            {
                var response = await _http.DeleteAsync($"api/vacancies/{id}");
                return response.IsSuccessStatusCode;
            }
            catch
            {
                return false;
            }
        }
    }
}
