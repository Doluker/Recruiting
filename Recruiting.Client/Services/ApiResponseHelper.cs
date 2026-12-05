using System.Net.Http.Json;
using Recruiting.Shared.DTOs;

namespace Recruiting.Client.Services;

internal static class ApiResponseHelper
{
    public static async Task<string> ReadErrorMessageAsync(HttpResponseMessage response, string fallback)
    {
        try
        {
            var err = await response.Content.ReadFromJsonAsync<ApiError>();
            if (!string.IsNullOrWhiteSpace(err?.Message))
                return err.Message;
        }
        catch
        {
            // Ответ не в формате JSON ApiError
        }

        try
        {
            var text = await response.Content.ReadAsStringAsync();
            if (!string.IsNullOrWhiteSpace(text) && !text.TrimStart().StartsWith('<'))
                return text;
        }
        catch
        {
            // Игнорируем ошибку чтения тела
        }

        return $"{fallback} ({(int)response.StatusCode})";
    }
}
