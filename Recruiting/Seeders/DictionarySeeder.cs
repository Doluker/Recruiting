using Microsoft.EntityFrameworkCore;
using Recruiting.Models;
using Recruiting.Shared.Enums;

namespace Recruiting.Seeders;

public static class DictionarySeeder
{

    /// <summary>
    /// Заполняет справочники. Id берутся из enum'ов — поэтому enum и БД не могут разъехаться.
    /// Идемпотентно: недостающие строки добавляются, существующие не трогаются.
    /// </summary>
    public static async Task SeedAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DataBaseContext>();
        var config = scope.ServiceProvider.GetRequiredService<IConfiguration>();

        // ── Справочники с enum'ами ──────────────────────────────────────
        await Seed(db.Roles, new List<Role>
        {
            new() { Id = (int)RoleEnum.Admin, Name = "Admin" },
            new() { Id = (int)RoleEnum.Hr,     Name = "HR" }
        }, r => r.Id);

        await Seed(db.Sources, new List<Source>
        {
            new() { Id = (int)SourceEnum.Manual,     Name = "Вручную" },
            new() { Id = (int)SourceEnum.Hh,         Name = "hh.ru" },
            new() { Id = (int)SourceEnum.HabrCareer, Name = "Habr Career" },
            new() { Id = (int)SourceEnum.Nejkareru,  Name = "Nejkareru" }
        }, s => s.Id);

        await Seed(db.VacancyStatuses, new List<VacancyStatus>
        {
            new() { Id = (int)VacancyStatusEnum.Draft,    Name = "Черновик" },
            new() { Id = (int)VacancyStatusEnum.Active,   Name = "Активна" },
            new() { Id = (int)VacancyStatusEnum.Closed,   Name = "Закрыта" },
            new() { Id = (int)VacancyStatusEnum.Archived, Name = "В архиве" }
        }, s => s.Id);

        await Seed(db.FunnelStatuses, new List<FunnelStatus>
        {
            new() { Id = (int)FunnelStatusEnum.New,       Name = "Новый" },
            new() { Id = (int)FunnelStatusEnum.Screening, Name = "Скрининг" },
            new() { Id = (int)FunnelStatusEnum.Invited,   Name = "Приглашён" },
            new() { Id = (int)FunnelStatusEnum.Interview, Name = "Интервью" },
            new() { Id = (int)FunnelStatusEnum.Rejected,  Name = "Отказ" },
            new() { Id = (int)FunnelStatusEnum.Hired,     Name = "Нанят" }
        }, s => s.Id);

        await Seed(db.LetterKinds, new List<LetterKind>
        {
            new() { Id = (int)LetterKindEnum.Invitation, Name = "Приглашение" },
            new() { Id = (int)LetterKindEnum.Rejection,  Name = "Отказ" },
            new() { Id = (int)LetterKindEnum.Screening,  Name = "Скрининг" }
        }, s => s.Id);

        await Seed(db.LetterStatuses, new List<LetterStatus>
        {
            new() { Id = (int)LetterStatusEnum.Queued, Name = "В очереди" },
            new() { Id = (int)LetterStatusEnum.Sent,   Name = "Отправлено" },
            new() { Id = (int)LetterStatusEnum.Failed, Name = "Ошибка" }
        }, s => s.Id);

        await Seed(db.ParseJobStatuses, new List<ParseJobStatus>
        {
            new() { Id = (int)ParseJobStatusEnum.Pending,           Name = "Ожидает" },
            new() { Id = (int)ParseJobStatusEnum.Running,           Name = "В работе" },
            new() { Id = (int)ParseJobStatusEnum.Completed,         Name = "Готово" },
            new() { Id = (int)ParseJobStatusEnum.Failed,            Name = "Ошибка" },
            new() { Id = (int)ParseJobStatusEnum.NeedsManualReview, Name = "Требует ручной проверки" }
        }, s => s.Id);

        await Seed(db.ResumeContentTypes, new List<ResumeContentType>
        {
            new() { Id = (int)ResumeContentTypeEnum.Pdf,  Name = "application/pdf" },
            new() { Id = (int)ResumeContentTypeEnum.Doc,  Name = "application/msword" },
            new() { Id = (int)ResumeContentTypeEnum.Docx, Name = "application/vnd.openxmlformats-officedocument.wordprocessingml.document" }
        }, s => s.Id);

        await Seed(db.Educations, new List<Education>
        {
            new() { Id = 1, Name = "Среднее" },
            new() { Id = 2, Name = "Среднее специальное" },
            new() { Id = 3, Name = "Неоконченное высшее" },
            new() { Id = 4, Name = "Высшее" },
            new() { Id = 5, Name = "Бакалавр" },
            new() { Id = 6, Name = "Магистр" },
            new() { Id = 7, Name = "Аспирантура / PhD" }
        }, e => e.Id);

        await db.SaveChangesAsync();

        await SeedAdminUserAsync(db, config);
        await FixSequencesAsync(db);
    }

    /// <summary>Добавляет только те строки, которых ещё нет (по Id).</summary>
    private static async Task Seed<T>(DbSet<T> set, List<T> items, Func<T, int> idSelector)
        where T : class
    {
        var existing = await set.ToListAsync();
        var existingIds = existing.Select(idSelector).ToHashSet();
        var missing = items.Where(x => !existingIds.Contains(idSelector(x))).ToList();

        if (missing.Count > 0)
            await set.AddRangeAsync(missing);
    }

    /// <summary>
    /// Сид с id=0 ломает sequence (identity стартует с 1) → следующий INSERT конфликтует по PK.
    /// Сдвигаем sequence за max(id).
    /// </summary>
    private static async Task FixSequencesAsync(DataBaseContext db)
    {
        string[] tables =
        [
            "Roles", "Sources", "Cities", "Educations", "Positions", "Skills",
            "VacancyStatuses", "FunnelStatuses", "LetterKinds", "ParseJobStatuses", "ResumeContentTypes"
        ];

        foreach (var table in tables)
        {
            var sql = string.Format("""SELECT setval('"{0}_Id_seq"', COALESCE((SELECT MAX("Id") FROM "{0}"), 0) + 1, false);""", table);
            await db.Database.ExecuteSqlRawAsync(sql);
        }
    }
    private static async Task SeedAdminUserAsync(DataBaseContext db, IConfiguration config)
    {
        var adminEmail = config["Admin:Email"];
        var adminUserName = config["Admin:UserName"];
        var adminPassword = config["Admin:Password"];
        if (string.IsNullOrWhiteSpace(adminEmail) || string.IsNullOrWhiteSpace(adminUserName) || string.IsNullOrWhiteSpace(adminPassword)) return;
        var adminExists = await db.Users.AnyAsync(u => u.RoleId == (int)RoleEnum.Admin || u.Email == adminEmail);
        if (!adminExists && config["Admin:Email"] != null && config["Admin:UserName"] != null && config["Admin:Password"] != null)
        {
            var adminUser = new User
            {
                Email = config["Admin:Email"],
                UserName = config["Admin:UserName"],
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(config["Admin:Password"]),
                RoleId = (int)RoleEnum.Admin,
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            };
            await db.Users.AddAsync(adminUser);
            await db.SaveChangesAsync();
        }
    }
}