using Recruiting.Shared.DTOs;

namespace Recruiting.Interfaces;

public interface ILetterService
{
    Task<PagedResult<LetterDTO>> GetLettersAsync(LetterFilter filter, CancellationToken ct = default);
    Task<(bool Success, string? Error, int? Id)> CreateLetterAsync(CreateLetterRequest request, CancellationToken ct = default);
    Task<(bool Success, string? Error)> SendLetterAsync(int id, CancellationToken ct = default);
    Task<(bool Success, string? Error)> DeleteLetterAsync(int id, CancellationToken ct = default);
}
