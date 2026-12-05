using System;

namespace Recruiting.Shared.DTOs
{
    /// <summary>
    /// Секретный токен клиенту не отдаём — только признак, что он есть.
    /// </summary>
    public record UserSettingsDTO(int Id, bool HasHhToken, DateTime UpdatedAt);
}
