namespace Recruiting.Shared.DTOs
{
    public record ApplicationDTO(
        int Id,
        int VacancyId,
        string VacancyTitle,
        int CandidateId,
        string CandidateName,
        decimal? Score,
        decimal? SkillsScore,
        decimal? ExperienceScore,
        decimal? EducationScore,
        DateTime CreatedAt,
        DateTime UpdatedAt);

    public record CreateApplicationRequest(int VacancyId, int CandidateId);

    public record ApplicationFilter(
        int? VacancyId,
        int? CandidateId,
        int Page = 1,
        int PageSize = 20);
}
