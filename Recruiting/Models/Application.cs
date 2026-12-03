using System;
using System.Collections.Generic;

namespace Recruiting.Models;

public partial class Application
{
    public int Id { get; set; }

    public int VacancyId { get; set; }

    public int CandidateId { get; set; }

    public decimal? Score { get; set; }

    public decimal? SkillsScore { get; set; }

    public decimal? ExperienceScore { get; set; }

    public decimal? EducationScore { get; set; }

    public string? RejectReason { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public virtual Candidate Candidate { get; set; } = null!;





    public virtual Vacancy Vacancy { get; set; } = null!;
}
