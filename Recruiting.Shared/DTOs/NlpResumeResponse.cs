using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace Recruiting.Shared.DTOs
{
    public class NlpParseResult
    {
        public NlpResumeResponse Response { get; set; } = null!;
        public string RawJson { get; set; } = string.Empty;
    }

    public class NlpResumeResponse
    {
        [JsonPropertyName("schema_version")]
        public string SchemaVersion { get; set; } = "2.0";

        [JsonPropertyName("pii_vault")]
        public NlpPiiVault PiiVault { get; set; } = new();

        [JsonPropertyName("candidate_profile")]
        public NlpCandidateProfile CandidateProfile { get; set; } = new();

        [JsonPropertyName("anonymized_text")]
        public string AnonymizedText { get; set; } = string.Empty;
    }

    public class NlpPiiVault
    {
        [JsonPropertyName("full_name")]
        public string? FullName { get; set; }

        [JsonPropertyName("first_name")]
        public string? FirstName { get; set; }

        [JsonPropertyName("last_name")]
        public string? LastName { get; set; }

        [JsonPropertyName("patronymic")]
        public string? Patronymic { get; set; }

        [JsonPropertyName("birth_date")]
        public string? BirthDate { get; set; }

        [JsonPropertyName("age")]
        public int? Age { get; set; }

        [JsonPropertyName("contacts")]
        public NlpContactsVault Contacts { get; set; } = new();
    }

    public class NlpContactsVault
    {
        [JsonPropertyName("phones")]
        public List<string> Phones { get; set; } = new();

        [JsonPropertyName("emails")]
        public List<string> Emails { get; set; } = new();

        [JsonPropertyName("telegram")]
        public string? Telegram { get; set; }

        [JsonPropertyName("whatsapp")]
        public string? Whatsapp { get; set; }

        [JsonPropertyName("github")]
        public string? Github { get; set; }

        [JsonPropertyName("linkedin")]
        public string? Linkedin { get; set; }

        [JsonPropertyName("handles")]
        public List<string> Handles { get; set; } = new();

        [JsonPropertyName("other_links")]
        public List<string> OtherLinks { get; set; } = new();
    }

    public class NlpCandidateProfile
    {
        [JsonPropertyName("target_position")]
        public string? TargetPosition { get; set; }

        [JsonPropertyName("grade")]
        public string? Grade { get; set; }

        [JsonPropertyName("total_experience_years")]
        public double TotalExperienceYears { get; set; }

        [JsonPropertyName("avg_tenure_months")]
        public int? AvgTenureMonths { get; set; }

        [JsonPropertyName("management")]
        public NlpManagement? Management { get; set; }

        [JsonPropertyName("compensation")]
        public List<NlpCompensation> Compensation { get; set; } = new();

        [JsonPropertyName("logistics")]
        public NlpLogistics? Logistics { get; set; }

        [JsonPropertyName("domains")]
        public List<string> Domains { get; set; } = new();

        [JsonPropertyName("experience_timeline")]
        public List<NlpExperienceItem> ExperienceTimeline { get; set; } = new();

        [JsonPropertyName("education")]
        public NlpEducation? Education { get; set; }

        [JsonPropertyName("certifications")]
        public List<string> Certifications { get; set; } = new();

        [JsonPropertyName("skills")]
        public NlpSkills? Skills { get; set; }

        [JsonPropertyName("spoken_languages")]
        public List<NlpSpokenLanguage> SpokenLanguages { get; set; } = new();

        [JsonPropertyName("ai_assessment")]
        public NlpAiAssessment? AiAssessment { get; set; }
    }

    public class NlpManagement
    {
        [JsonPropertyName("has_management_experience")]
        public bool HasManagementExperience { get; set; }

        [JsonPropertyName("max_team_size")]
        public int? MaxTeamSize { get; set; }

        [JsonPropertyName("managed_roles")]
        public List<string> ManagedRoles { get; set; } = new();
    }

    public class NlpCompensation
    {
        [JsonPropertyName("amount_min")]
        public int? AmountMin { get; set; }

        [JsonPropertyName("currency")]
        public string? Currency { get; set; }

        [JsonPropertyName("period")]
        public string? Period { get; set; }

        [JsonPropertyName("tax_type")]
        public string? TaxType { get; set; }
    }

    public class NlpLogistics
    {
        [JsonPropertyName("current_city")]
        public string? CurrentCity { get; set; }

        [JsonPropertyName("current_country")]
        public string? CurrentCountry { get; set; }

        [JsonPropertyName("work_formats")]
        public List<string> WorkFormats { get; set; } = new();

        [JsonPropertyName("relocation_targets")]
        public List<string> RelocationTargets { get; set; } = new();

        [JsonPropertyName("citizenship")]
        public List<string> Citizenship { get; set; } = new();

        [JsonPropertyName("work_permits")]
        public List<string> WorkPermits { get; set; } = new();
    }

    public class NlpExperienceItem
    {
        [JsonPropertyName("company_placeholder")]
        public string? CompanyPlaceholder { get; set; }

        [JsonPropertyName("location")]
        public string? Location { get; set; }

        [JsonPropertyName("role")]
        public string? Role { get; set; }

        [JsonPropertyName("start_date")]
        public string? StartDate { get; set; }

        [JsonPropertyName("end_date")]
        public string? EndDate { get; set; }

        [JsonPropertyName("duration_months")]
        public int? DurationMonths { get; set; }

        [JsonPropertyName("key_metrics")]
        public List<string> KeyMetrics { get; set; } = new();

        [JsonPropertyName("stack")]
        public List<string> Stack { get; set; } = new();
    }

    public class NlpEducation
    {
        [JsonPropertyName("highest_degree")]
        public string? HighestDegree { get; set; }

        [JsonPropertyName("institution")]
        public string? Institution { get; set; }

        [JsonPropertyName("field_of_study")]
        public string? FieldOfStudy { get; set; }

        [JsonPropertyName("graduation_year")]
        public int? GraduationYear { get; set; }
    }

    public class NlpSkills
    {
        [JsonPropertyName("languages")]
        public List<string> Languages { get; set; } = new();

        [JsonPropertyName("databases_and_brokers")]
        public List<string> DatabasesAndBrokers { get; set; } = new();

        [JsonPropertyName("devops_and_cloud")]
        public List<string> DevopsAndCloud { get; set; } = new();

        [JsonPropertyName("architecture_and_api")]
        public List<string> ArchitectureAndApi { get; set; } = new();

        public IEnumerable<string> GetAllSkills() =>
            Languages
                .Concat(DatabasesAndBrokers)
                .Concat(DevopsAndCloud)
                .Concat(ArchitectureAndApi)
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Select(s => s.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase);
    }

    public class NlpSpokenLanguage
    {
        [JsonPropertyName("language")]
        public string Language { get; set; } = string.Empty;

        [JsonPropertyName("level")]
        public string? Level { get; set; }
    }

    public class NlpAiAssessment
    {
        [JsonPropertyName("summary")]
        public string? Summary { get; set; }

        [JsonPropertyName("strengths")]
        public List<string> Strengths { get; set; } = new();

        [JsonPropertyName("risks_or_notes")]
        public List<string> RisksOrNotes { get; set; } = new();
    }
}