using Recruiting.Interfaces;
using Recruiting.Models;
using Recruiting.Shared.Enums;
using Microsoft.EntityFrameworkCore;
using Recruiting.Shared.Helpers;

namespace Recruiting.Background
{
    public class ResumeParsingWorker : BackgroundService
    {
        private readonly IServiceProvider _serviceProvider;
        private readonly ILogger<ResumeParsingWorker> _logger;
        public ResumeParsingWorker(IServiceProvider serviceProvider, ILogger<ResumeParsingWorker> logger)
        {
            _serviceProvider = serviceProvider;
            _logger = logger;
        }
        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation("Фоновый воркер обработки резюме запущен.");
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    bool processedAny = await ProcessNextJobAsync(stoppingToken);

                    // Если задач не было — ждем 3 секунды перед следующим опросом базы
                    if (!processedAny)
                    {
                        await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken);
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Ошибка в фоновом воркере обработки резюме");
                    await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
                }
            }
        }
        private async Task<bool> ProcessNextJobAsync(CancellationToken ct)
        {
            using var scope = _serviceProvider.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<DataBaseContext>();
            var storage = scope.ServiceProvider.GetRequiredService<IStorageService>();
            var extractor = scope.ServiceProvider.GetRequiredService<IPdfTextExtractor>();
            var nlpClient = scope.ServiceProvider.GetRequiredService<INlpService>();

            var now = DateTime.UtcNow;
            var job = await db.ParseJobs
                .Include(j => j.ResumeFile)
                .Where(j => j.ParseJobStatusId == (int)ParseJobStatusEnum.Pending ||
                           (j.ParseJobStatusId == (int)ParseJobStatusEnum.Running && j.LockedUntil < now))
                .OrderBy(j => j.CreatedAt)
                .FirstOrDefaultAsync(ct);

            if (job == null) return false;

            job.ParseJobStatusId = (int)ParseJobStatusEnum.Running;
            job.StartedAt = DateTime.UtcNow;
            job.LockedUntil = DateTime.UtcNow.AddMinutes(10);
            job.Attempts++;
            await db.SaveChangesAsync(ct);

            try
            {
                _logger.LogInformation("Обработка резюме #{ResumeFileId} (попытка {Attempt})...", job.ResumeFileId, job.Attempts);

                await using var pdfStream = await storage.DownloadAsync(job.ResumeFile.ObjectKey, ct);
                var text = await extractor.ExtractTextAsync(pdfStream, ct);

                if (string.IsNullOrWhiteSpace(text))
                {
                    job.ParseJobStatusId = (int)ParseJobStatusEnum.NeedsManualReview;
                    job.Error = "В PDF отсутствует текстовый слой (возможно, скан).";
                }
                else
                {
                    // 1. Отправляем сырой текст в Python NLP + LLM сервис
                    var nlpResult = await nlpClient.ParseResumeAsync(text, ct);
                    var data = nlpResult.Response;
                    var pii = data.PiiVault;
                    var profile = data.CandidateProfile;

                    // 2. Создаем карточку кандидата (если файл еще не привязан)
                    if (job.ResumeFile.CandidateId == null)
                    {
                        var candidate = new Candidate
                        {
                            OwnerId = job.ResumeFile.OwnerId,
                            Surname = pii.LastName,
                            Name = pii.FirstName,
                            Patronymic = pii.Patronymic,
                            Email = pii.Contacts.Emails.FirstOrDefault(),
                            Phone = pii.Contacts.Phones.FirstOrDefault(),
                            ExperienceYears = (int)Math.Round(profile.TotalExperienceYears),
                            SourceId = (int)SourceEnum.Manual,
                            SourceUrl = pii.Contacts.Github ?? pii.Contacts.Linkedin ?? pii.Contacts.Telegram,
                            CreatedAt = DateTime.UtcNow,
                            UpdatedAt = DateTime.UtcNow
                        };

                        // Подбор или создание должности
                        if (!string.IsNullOrWhiteSpace(profile.TargetPosition))
                        {
                            var posName = profile.TargetPosition.Trim();
                            var position = await db.Positions
                                .FirstOrDefaultAsync(p => p.Name.ToLower() == posName.ToLower(), ct);
                            if (position == null)
                            {
                                position = new Position { Name = posName };
                                db.Positions.Add(position);
                                await db.SaveChangesAsync(ct);
                            }
                            candidate.PositionId = position.Id;
                        }

                        // Подбор города
                        if (!string.IsNullOrWhiteSpace(profile.Logistics?.CurrentCity))
                        {
                            var cityName = profile.Logistics.CurrentCity.Trim();
                            var city = await db.Cities
                                .FirstOrDefaultAsync(c => c.Name.ToLower() == cityName.ToLower(), ct);
                            if (city == null)
                            {
                                city = new City { Name = cityName };
                                db.Cities.Add(city);
                                await db.SaveChangesAsync(ct);
                            }
                            candidate.CityId = city.Id;
                        }

                        // Подбор уровня образования
                        if (!string.IsNullOrWhiteSpace(profile.Education?.HighestDegree))
                        {
                            var degree = profile.Education.HighestDegree.Trim().ToLower();
                            var education = await db.Educations
                                .FirstOrDefaultAsync(e => e.Name.ToLower().Contains(degree) || degree.Contains(e.Name.ToLower()), ct);
                            if (education != null)
                            {
                                candidate.EducationId = education.Id;
                            }
                        }

                        db.Candidates.Add(candidate);
                        await db.SaveChangesAsync(ct);

                        // Привязка навыков (создаем отсутствующие в справочнике)
                        var skillNames = profile.Skills?.GetAllSkills().ToList() ?? new List<string>();
                        if (skillNames.Count > 0)
                        {
                            var lowerNames = skillNames.Select(s => s.ToLower()).ToList();
                            var existingSkills = await db.Skills
                                .Where(s => lowerNames.Contains(s.Name.ToLower()))
                                .ToListAsync(ct);

                            foreach (var skillName in skillNames)
                            {
                                var skill = existingSkills.FirstOrDefault(s =>
                                    string.Equals(s.Name, skillName, StringComparison.OrdinalIgnoreCase));

                                if (skill == null)
                                {
                                    skill = new Skill { Name = skillName };
                                    db.Skills.Add(skill);
                                    await db.SaveChangesAsync(ct);
                                    existingSkills.Add(skill);
                                }

                                db.CandidateSkills.Add(new CandidateSkill
                                {
                                    CandidateId = candidate.Id,
                                    SkillId = skill.Id
                                });
                            }
                        }

                        job.ResumeFile.CandidateId = candidate.Id;
                    }
                    if (!string.IsNullOrWhiteSpace(nlpResult.RawJson))
                    {
                        var jsonBytes = System.Text.Encoding.UTF8.GetBytes(nlpResult.RawJson);
                        await using var jsonStream = new MemoryStream(jsonBytes);
                        job.ResumeFile.ParsedJsonKey = await storage.UploadAsync(
                            jsonStream,
                            $"parsed_{job.ResumeFile.Id}.json",
                            "application/json",
                            jsonBytes.Length,
                            ct);
                    }
                    // Сохраняем обезличенный текст (для безопасного поиска/просмотра)
                    job.ResumeFile.ExtractedText = !string.IsNullOrWhiteSpace(data.AnonymizedText)
                        ? data.AnonymizedText
                        : text;
                    job.ResumeFile.ProcessedAt = DateTime.UtcNow;
                    job.ParseJobStatusId = (int)ParseJobStatusEnum.Completed;
                    job.Error = null;
                }
                if (job.VacancyId.HasValue && job.ResumeFile.CandidateId.HasValue)
                {
                    var vacancyId = job.VacancyId.Value;
                    var candidateId = job.ResumeFile.CandidateId.Value;

                    var exists = await db.Applications
                        .AnyAsync(a => a.VacancyId == vacancyId && a.CandidateId == candidateId, ct);

                    if (!exists)
                    {
                        var vacancy = await db.Vacancies
                            .Include(v => v.VacancySkills).ThenInclude(vs => vs.Skill)
                            .FirstOrDefaultAsync(v => v.Id == vacancyId, ct);

                        var cand = await db.Candidates
                            .Include(c => c.CandidateSkills).ThenInclude(cs => cs.Skill)
                            .FirstOrDefaultAsync(c => c.Id == candidateId, ct);

                        decimal? score = null, skillsScore = null, expScore = null, eduScore = null;
                        if (vacancy != null && cand != null)
                        {
                            var match = MatchScoringHelper.Calculate(
                                vacancy.VacancySkills.Select(vs => (vs.Skill.Name, vs.IsRequired)),
                                vacancy.ExperienceYears,
                                vacancy.EducationId,
                                cand.CandidateSkills.Select(cs => cs.Skill.Name),
                                cand.ExperienceYears,
                                cand.EducationId);

                            score = match.TotalScore;
                            skillsScore = match.SkillsScore;
                            expScore = match.ExperienceScore;
                            eduScore = match.EducationScore;
                        }

                        db.Applications.Add(new Application
                        {
                            VacancyId = vacancyId,
                            CandidateId = candidateId,
                            ApplicationStatusId = (int)FunnelStatusEnum.New,
                            Score = score,
                            SkillsScore = skillsScore,
                            ExperienceScore = expScore,
                            EducationScore = eduScore,
                            CreatedAt = DateTime.UtcNow,
                            UpdatedAt = DateTime.UtcNow
                        });
                    }
                }

                job.FinishedAt = DateTime.UtcNow;
                await db.SaveChangesAsync(ct);
                job.FinishedAt = DateTime.UtcNow;
                await db.SaveChangesAsync(ct);
                _logger.LogInformation("Резюме #{ResumeFileId} успешно обработано и кандидат сохранён.", job.ResumeFileId);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Ошибка обработки резюме #{ResumeFileId}", job.ResumeFileId);
                job.Error = ex.Message;
                if (job.Attempts >= 3)
                {
                    job.ParseJobStatusId = (int)ParseJobStatusEnum.Failed;
                    job.FinishedAt = DateTime.UtcNow;
                }
                else
                {
                    job.ParseJobStatusId = (int)ParseJobStatusEnum.Pending;
                    job.LockedUntil = null;
                }
                await db.SaveChangesAsync(ct);
            }
            return true;
        }
    }
}
