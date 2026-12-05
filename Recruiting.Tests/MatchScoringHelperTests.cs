using Recruiting.Shared.Helpers;

namespace Recruiting.Tests;

public class MatchScoringHelperTests
{
    [Fact]
    public void Calculate_WhenAllCriteriaMatch_Returns100Percent()
    {
        var result = MatchScoringHelper.Calculate(
            vacancySkills: [("C#", true), ("PostgreSQL", false)],
            requiredExpYears: 3,
            requiredEducationId: 5,
            candidateSkills: ["c#", "postgresql", "Docker"],
            candidateExpYears: 5,
            candidateEducationId: 6);

        Assert.Equal(100m, result.SkillsScore);
        Assert.Equal(100m, result.ExperienceScore);
        Assert.Equal(100m, result.EducationScore);
        Assert.Equal(100m, result.TotalScore);
    }

    [Fact]
    public void Calculate_WhenVacancyHasNoRequirements_Returns100Percent()
    {
        var result = MatchScoringHelper.Calculate(
            vacancySkills: [],
            requiredExpYears: null,
            requiredEducationId: null,
            candidateSkills: [],
            candidateExpYears: null,
            candidateEducationId: null);

        Assert.Equal(100m, result.TotalScore);
    }

    [Fact]
    public void Calculate_WeightsRequiredSkillsDoubleComparedToOptional()
    {
        // Required (weight 2) matched + Optional (weight 1) missed => 2 / 3 = 66.67%
        var result = MatchScoringHelper.Calculate(
            vacancySkills: [("C#", true), ("Docker", false)],
            requiredExpYears: null,
            requiredEducationId: null,
            candidateSkills: ["  c#  "],
            candidateExpYears: null,
            candidateEducationId: null);

        Assert.Equal(66.67m, result.SkillsScore);
        Assert.Equal(Math.Round(66.67m * 0.60m + 100m * 0.25m + 100m * 0.15m, 2), result.TotalScore);
    }

    [Fact]
    public void Calculate_PartialExperienceAndEducation_ComputesProportionalScores()
    {
        var result = MatchScoringHelper.Calculate(
            vacancySkills: [],
            requiredExpYears: 4,
            requiredEducationId: 6,
            candidateSkills: [],
            candidateExpYears: 2,
            candidateEducationId: 3);

        Assert.Equal(100m, result.SkillsScore);
        Assert.Equal(50m, result.ExperienceScore);
        Assert.Equal(50m, result.EducationScore);
        Assert.Equal(80m, result.TotalScore);
    }

    [Fact]
    public void Calculate_NegativeOrNullCandidateExperience_ClampsToZero()
    {
        var result = MatchScoringHelper.Calculate(
            vacancySkills: [("C#", true)],
            requiredExpYears: 5,
            requiredEducationId: 4,
            candidateSkills: [],
            candidateExpYears: -2,
            candidateEducationId: null);

        Assert.Equal(0m, result.SkillsScore);
        Assert.Equal(0m, result.ExperienceScore);
        Assert.Equal(0m, result.EducationScore);
        Assert.Equal(0m, result.TotalScore);
    }
}
