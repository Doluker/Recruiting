using Recruiting.Shared.DTOs;

namespace Recruiting.Client.Interfaces;

public interface ILetterServiceClient
{
    Task<PagedResult<LetterDTO>?> GetLettersAsync(LetterFilter? filter = null);
    Task<(bool Success, string? Error, int? Id)> CreateLetterAsync(CreateLetterRequest request);
    Task<(bool Success, string? Error)> SendLetterAsync(int id);
    Task<(bool Success, string? Error)> DeleteLetterAsync(int id);
}
