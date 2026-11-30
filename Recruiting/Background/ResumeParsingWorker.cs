using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using Recruiting.Interfaces;
using Recruiting.Models;
using Recruiting.Options;
using Recruiting.Services;
using Recruiting.Shared.Enums;
using Recruiting.Shared.Helpers;

namespace Recruiting.Background
{
    public class ResumeParsingWorker : BackgroundService
    {
        private readonly IServiceProvider _serviceProvider;
        private readonly ILogger<ResumeParsingWorker> _logger;
        private readonly RabbitMqOptions _rabbitOptions;

        public ResumeParsingWorker(
            IServiceProvider serviceProvider,
            ILogger<ResumeParsingWorker> logger,
            IOptions<RabbitMqOptions> rabbitOptions)
        {
            _serviceProvider = serviceProvider;
            _logger = logger;
            _rabbitOptions = rabbitOptions.Value;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation("RabbitMQ consumer started for queue {Queue}.", _rabbitOptions.QueueName);

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    var factory = new ConnectionFactory
                    {
                        HostName = _rabbitOptions.HostName,
                        Port = _rabbitOptions.Port,
                        UserName = _rabbitOptions.UserName,
                        Password = _rabbitOptions.Password
                    };

                    await using var connection = await factory.CreateConnectionAsync(stoppingToken);
                    await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);

                    await channel.QueueDeclareAsync(
                        queue: _rabbitOptions.QueueName,
                        durable: true,
                        exclusive: false,
                        autoDelete: false,
                        arguments: null,
                        cancellationToken: stoppingToken);

                    await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: 1, global: false, cancellationToken: stoppingToken);

                    var consumer = new AsyncEventingBasicConsumer(channel);
                    consumer.ReceivedAsync += async (_, ea) =>
                    {
                        var json = Encoding.UTF8.GetString(ea.Body.ToArray());
                        var msg = JsonSerializer.Deserialize<ParseJobMessage>(json);

                        if (msg == null)
                        {
                            await channel.BasicAckAsync(ea.DeliveryTag, false, stoppingToken);
                            return;
                        }

                        var ack = await ProcessJobAsync(msg.ParseJobId, stoppingToken);
                        if (ack)
                        {
                            await channel.BasicAckAsync(ea.DeliveryTag, false, stoppingToken);
                        }
                        else
                        {
                            await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken);
                            await channel.BasicNackAsync(ea.DeliveryTag, false, requeue: true, stoppingToken);
                        }
                    };

                    await channel.BasicConsumeAsync(
                        queue: _rabbitOptions.QueueName,
                        autoAck: false,
                        consumer: consumer,
                        cancellationToken: stoppingToken);

                    await Task.Delay(Timeout.Infinite, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "RabbitMQ connection error, retrying in 5s...");
                    await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
                }
            }
        }

        private async Task<bool> ProcessJobAsync(int parseJobId, CancellationToken ct)
        {
            using var scope = _serviceProvider.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<DataBaseContext>();
            var storage = scope.ServiceProvider.GetRequiredService<IStorageService>();
            var extractor = scope.ServiceProvider.GetRequiredService<IPdfTextExtractor>();
            var nlpClient = scope.ServiceProvider.GetRequiredService<INlpService>();

            var job = await db.ParseJobs
                .Include(j => j.ResumeFile)
                .FirstOrDefaultAsync(j => j.Id == parseJobId, ct);

            if (job == null) return true;

            job.ParseJobStatusId = (int)ParseJobStatusEnum.Running;
            job.StartedAt = DateTime.UtcNow;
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
                        var skillNames = (profile.Skills?.GetAllSkills() ?? Enumerable.Empty<string>()).Select(NormalizeSkillName).Where(s => !string.IsNullOrEmpty(s)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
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
                    await db.SaveChangesAsync(ct);
                    return false;
                }
                await db.SaveChangesAsync(ct);
            }
            return true;
        }

        private static readonly Dictionary<string, string> SkillAliases = new(StringComparer.OrdinalIgnoreCase)
        {
            ["js"] = "JavaScript",
            ["ts"] = "TypeScript",
            ["postgres"] = "PostgreSQL",
            ["postgre"] = "PostgreSQL",
            ["postgresql"] = "PostgreSQL",
            ["csharp"] = "C#",
            ["c #"] = "C#",
            ["dotnet"] = ".NET",
            [".net core"] = ".NET",
            ["asp.net core"] = "ASP.NET Core",
            ["k8s"] = "Kubernetes",
            ["react.js"] = "React",
            ["reactjs"] = "React",
            ["vue.js"] = "Vue",
            ["vuejs"] = "Vue",
            ["node.js"] = "Node.js",
            ["nodejs"] = "Node.js",
            ["golang"] = "Go",
            ["mssql"] = "MS SQL Server",
            ["ms sql"] = "MS SQL Server"
        };

        private static string NormalizeSkillName(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
            var cleaned = string.Join(" ", raw.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            if (cleaned.Length > 35 || cleaned.Split(' ').Length > 3)
                return string.Empty;
            return SkillAliases.TryGetValue(cleaned, out var canonical) ? canonical : cleaned;
        }
    }
}
