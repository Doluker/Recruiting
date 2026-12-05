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
using Recruiting.Shared.DTOs;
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
                        try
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
                        }
                        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                        {
                            // Идёт остановка приложения — сообщение вернётся в очередь после закрытия канала
                        }
                        catch (Exception ex)
                        {
                            _logger.LogError(ex, "Ошибка в обработчике RabbitMQ-сообщения (DeliveryTag={DeliveryTag}).", ea.DeliveryTag);
                            try
                            {
                                await channel.BasicNackAsync(ea.DeliveryTag, false, requeue: false, stoppingToken);
                            }
                            catch (Exception nackEx)
                            {
                                _logger.LogWarning(nackEx, "Не удалось отправить BasicNack для DeliveryTag={DeliveryTag}.", ea.DeliveryTag);
                            }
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
                    try
                    {
                        await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
                    }
                    catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                    {
                        break;
                    }
                }
            }
        }

        internal async Task<bool> ProcessJobAsync(int parseJobId, CancellationToken ct)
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
            if (job.ParseJobStatusId == (int)ParseJobStatusEnum.Completed) return true;

            job.ParseJobStatusId = (int)ParseJobStatusEnum.Running;
            job.StartedAt = DateTime.UtcNow;
            job.Attempts++;
            await db.SaveChangesAsync(ct);

            try
            {
                _logger.LogInformation("Обработка резюме #{ResumeFileId} (попытка {Attempt})...", job.ResumeFileId, job.Attempts);

                if (job.ResumeFile.ContentTypeId is not ((int)ResumeContentTypeEnum.Pdf or (int)ResumeContentTypeEnum.Docx))
                {
                    job.ParseJobStatusId = (int)ParseJobStatusEnum.NeedsManualReview;
                    job.Error = "Автоматический парсинг поддерживается только для PDF и DOCX-файлов.";
                    job.FinishedAt = DateTime.UtcNow;
                    await db.SaveChangesAsync(ct);
                    return true;
                }

                await using var pdfStream = await storage.DownloadAsync(job.ResumeFile.ObjectKey, ct);
                var text = job.ResumeFile.ContentTypeId == (int)ResumeContentTypeEnum.Docx
                    ? await extractor.ExtractDocxTextAsync(pdfStream, ct)
                    : await extractor.ExtractTextAsync(pdfStream, ct);

                if (string.IsNullOrWhiteSpace(text))
                {
                    job.ParseJobStatusId = (int)ParseJobStatusEnum.NeedsManualReview;
                    job.Error = job.ResumeFile.ContentTypeId == (int)ResumeContentTypeEnum.Docx
                        ? "В DOCX-файле не найден извлекаемый текст."
                        : "В PDF отсутствует текстовый слой (возможно, скан).";
                    job.FinishedAt = DateTime.UtcNow;
                    await db.SaveChangesAsync(ct);
                    return true;
                }

                // 1. Отправляем сырой текст в Python NLP + LLM сервис
                var nlpResult = await nlpClient.ParseResumeAsync(text, ct);
                var data = nlpResult.Response;

                // 2. Все изменения в БД выполняем в транзакции, чтобы не плодить дубли при ретраях
                await using var tx = await db.Database.BeginTransactionAsync(ct);

                if (job.ResumeFile.CandidateId == null)
                {
                    var candidate = await CreateCandidateFromNlpAsync(db, job.ResumeFile.OwnerId, data, ct);
                    job.ResumeFile.CandidateId = candidate.Id;
                }

                if (!string.IsNullOrWhiteSpace(nlpResult.RawJson))
                {
                    var jsonBytes = Encoding.UTF8.GetBytes(nlpResult.RawJson);
                    await using var jsonStream = new MemoryStream(jsonBytes);
                    job.ResumeFile.ParsedJsonKey = await storage.UploadAsync(
                        jsonStream,
                        $"parsed_{job.ResumeFile.Id}.json",
                        "application/json",
                        ct);
                }

                // Сохраняем обезличенный текст (для безопасного поиска/просмотра)
                job.ResumeFile.ExtractedText = !string.IsNullOrWhiteSpace(data.AnonymizedText)
                    ? data.AnonymizedText
                    : text;
                job.ResumeFile.ProcessedAt = DateTime.UtcNow;
                job.ParseJobStatusId = (int)ParseJobStatusEnum.Completed;
                job.Error = null;
                job.FinishedAt = DateTime.UtcNow;

                if (job.VacancyId.HasValue && job.ResumeFile.CandidateId.HasValue)
                {
                    await CreateApplicationIfNeededAsync(db, job.VacancyId.Value, job.ResumeFile.CandidateId.Value, ct);
                }

                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);

                _logger.LogInformation("Резюме #{ResumeFileId} успешно обработано и кандидат сохранён.", job.ResumeFileId);
                return true;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Ошибка обработки резюме #{ResumeFileId}", job.ResumeFileId);
                db.ChangeTracker.Clear();

                var failedJob = await db.ParseJobs.FirstOrDefaultAsync(j => j.Id == parseJobId, CancellationToken.None);
                if (failedJob == null) return true;

                failedJob.Error = ex.Message;
                if (failedJob.Attempts >= 3)
                {
                    failedJob.ParseJobStatusId = (int)ParseJobStatusEnum.Failed;
                    failedJob.FinishedAt = DateTime.UtcNow;
                    await db.SaveChangesAsync(CancellationToken.None);
                    return true;
                }

                failedJob.ParseJobStatusId = (int)ParseJobStatusEnum.Pending;
                await db.SaveChangesAsync(CancellationToken.None);
                return false;
            }
        }

        private static async Task<Candidate> CreateCandidateFromNlpAsync(
            DataBaseContext db,
            int ownerId,
            NlpResumeResponse data,
            CancellationToken ct)
        {
            var pii = data.PiiVault;
            var profile = data.CandidateProfile;

            var candidate = new Candidate
            {
                OwnerId = ownerId,
                Surname = Truncate(pii.LastName, 100),
                Name = Truncate(pii.FirstName, 100),
                Patronymic = Truncate(pii.Patronymic, 100),
                Email = Truncate(pii.Contacts.Emails.FirstOrDefault(), 100),
                Phone = Truncate(pii.Contacts.Phones.FirstOrDefault(), 100),
                ExperienceYears = (int)Math.Round(profile.TotalExperienceYears),
                SourceId = (int)SourceEnum.Manual,
                SourceUrl = pii.Contacts.Github ?? pii.Contacts.Linkedin ?? pii.Contacts.Telegram,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            if (!string.IsNullOrWhiteSpace(profile.TargetPosition))
            {
                var posName = Truncate(profile.TargetPosition.Trim(), 100)!;
                var position = await db.Positions
                    .FirstOrDefaultAsync(p => p.Name.ToLower() == posName.ToLower(), ct);

                if (position == null)
                {
                    position = new Position { Name = posName };
                    db.Positions.Add(position);
                }

                candidate.Position = position;
            }

            if (!string.IsNullOrWhiteSpace(profile.Logistics?.CurrentCity))
            {
                var cityName = Truncate(profile.Logistics.CurrentCity.Trim(), 200)!;
                var city = await db.Cities
                    .FirstOrDefaultAsync(c => c.Name.ToLower() == cityName.ToLower(), ct);

                if (city == null)
                {
                    city = new City { Name = cityName };
                    db.Cities.Add(city);
                }

                candidate.City = city;
            }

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
            var allSkills = (profile.Skills?.GetAllSkills() ?? Enumerable.Empty<string>())
                .Concat(profile.ExperienceTimeline.SelectMany(e => e.Stack));
            await AttachSkillsAsync(db, candidate, allSkills, ct);
            await db.SaveChangesAsync(ct);

            return candidate;
        }

        private static async Task AttachSkillsAsync(
            DataBaseContext db,
            Candidate candidate,
            IEnumerable<string>? rawSkills,
            CancellationToken ct)
        {
            var skillNames = (rawSkills ?? Enumerable.Empty<string>())
                .Select(NormalizeSkillName)
                .Where(s => !string.IsNullOrEmpty(s))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (skillNames.Count == 0) return;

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
                    existingSkills.Add(skill);
                }

                db.CandidateSkills.Add(new CandidateSkill
                {
                    Candidate = candidate,
                    Skill = skill
                });
            }
        }

        private static async Task CreateApplicationIfNeededAsync(
            DataBaseContext db,
            int vacancyId,
            int candidateId,
            CancellationToken ct)
        {
            var exists = await db.Applications
                .AnyAsync(a => a.VacancyId == vacancyId && a.CandidateId == candidateId, ct);

            if (exists) return;

            var vacancy = await db.Vacancies
                .Include(v => v.VacancySkills).ThenInclude(vs => vs.Skill)
                .FirstOrDefaultAsync(v => v.Id == vacancyId, ct);

            var cand = await db.Candidates
                .Include(c => c.CandidateSkills).ThenInclude(cs => cs.Skill)
                .FirstOrDefaultAsync(c => c.Id == candidateId, ct);

            if (vacancy == null || cand == null) return;

            var match = MatchScoringHelper.Calculate(
                vacancy.VacancySkills.Select(vs => (vs.Skill.Name, vs.IsRequired)),
                vacancy.ExperienceYears,
                vacancy.EducationId,
                cand.CandidateSkills.Select(cs => cs.Skill.Name),
                cand.ExperienceYears,
                cand.EducationId);

            db.Applications.Add(new Application
            {
                VacancyId = vacancyId,
                CandidateId = candidateId,
                Score = match.TotalScore,
                SkillsScore = match.SkillsScore,
                ExperienceScore = match.ExperienceScore,
                EducationScore = match.EducationScore,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            });
        }

        private static string? Truncate(string? value, int maxLength)
        {
            if (string.IsNullOrEmpty(value)) return value;
            return value.Length <= maxLength ? value : value[..maxLength];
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