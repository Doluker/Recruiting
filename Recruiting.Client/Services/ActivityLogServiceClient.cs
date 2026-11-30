using System.Net.Http.Json;
using Recruiting.Client.Interfaces;
using Recruiting.Shared.DTOs;

namespace Recruiting.Client.Services;

public class ActivityLogServiceClient : IActivityLogServiceClient
{
    private readonly HttpClient _http;

    public ActivityLogServiceClient(HttpClient http)
    {
        _http = http;
    }

    public async Task<PagedResult<ActivityLogDTO>?> GetLogsAsync(int page = 1, int pageSize = 50)
    {
        return await _http.GetFromJsonAsync<PagedResult<ActivityLogDTO>>($"api/activitylogs?page={page}&pageSize={pageSize}");
    }
}
