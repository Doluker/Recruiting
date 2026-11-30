using System;
using System.Collections.Generic;
using System.Text;

namespace Recruiting.Shared.Helpers
{
    public record MatchScoreResult(
        decimal SkillsScore,
        decimal ExperienceScore,
        decimal EducationScore,
        decimal TotalScore);
    public static class MatchScoringHelper
    {
        public static MatchScoreResult Calculate(
            IEnumerable<(string Name, bool IsRequired)> vacancySkills,
            int? requiredExpYears,
            int? requiredEducationId,
            IEnumerable<string> candidateSkills,
            int? candidateExpYears,
            int? candidateEducationId)
        {
            var vacList = vacancySkills.ToList();
            var candSet = new HashSet<string>(
                candidateSkills.Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s.Trim()),
                StringComparer.OrdinalIgnoreCase);
            // 1. Навыки (вес 60%): обязательные весят x2, желательные x1
            decimal skillsScore;
            if (vacList.Count == 0)
            {
                skillsScore = 100m;
            }
            else
            {
                decimal totalWeight = 0m;
                decimal matchedWeight = 0m;
                foreach (var (name, isRequired) in vacList)
                {
                    var weight = isRequired ? 2m : 1m;
                    totalWeight += weight;
                    if (candSet.Contains(name.Trim()))
                        matchedWeight += weight;
                }
                skillsScore = totalWeight > 0 ? Math.Round(matchedWeight / totalWeight * 100m, 2) : 100m;
            }
            // 2. Опыт (вес 25%)
            decimal expScore;
            if (!requiredExpYears.HasValue || requiredExpYears.Value <= 0)
            {
                expScore = 100m;
            }
            else
            {
                var candExp = Math.Max(0, candidateExpYears ?? 0);
                expScore = candExp >= requiredExpYears.Value
                    ? 100m
                    : Math.Round((decimal)candExp / requiredExpYears.Value * 100m, 2);
            }
            // 3. Образование (вес 15%, Id в сидере идут по возрастанию уровня 1..7, null = 0)
            decimal eduScore;
            if (!requiredEducationId.HasValue || requiredEducationId.Value <= 0)
            {
                eduScore = 100m;
            }
            else
            {
                var candEdu = Math.Max(0, candidateEducationId ?? 0);
                eduScore = candEdu >= requiredEducationId.Value
                    ? 100m
                    : Math.Round((decimal)candEdu / requiredEducationId.Value * 100m, 2);
            }
            var total = Math.Round(skillsScore * 0.60m + expScore * 0.25m + eduScore * 0.15m, 2);
            total = Math.Clamp(total, 0m, 100m);
            return new MatchScoreResult(skillsScore, expScore, eduScore, total);
        }
    }
}
