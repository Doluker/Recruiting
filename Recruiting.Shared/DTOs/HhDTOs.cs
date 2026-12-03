namespace Recruiting.Shared.DTOs;

public record HhStatusDTO(
    bool HasToken,
    bool IsValid,
    string? AccountName,
    string? EmployerName,
    string? EmployerId,
    string? Error = null);

public record HhSyncResultDTO(
    int VacanciesImported,
    int VacanciesUpdated,
    int CandidatesImported,
    int ApplicationsCreated,
    string Message);

public record HhPublicVacancyDTO(
    string Id,
    string Title,
    string? CompanyName,
    string? CityName,
    int? SalaryFrom,
    int? SalaryTo,
    string? Currency,
    string? ExperienceName,
    string Url,
    List<string> KeySkills);

public record HhPublicVacancySearchResult(
    List<HhPublicVacancyDTO> Items,
    int Found,
    int Page,
    int Pages,
    string? Error = null);
