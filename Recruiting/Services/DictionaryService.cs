using Microsoft.EntityFrameworkCore;
using Recruiting.Interfaces;
using Recruiting.Models;
using Recruiting.Shared.DTOs;

namespace Recruiting.Services;

public class DictionaryService : IDictionaryService
{
    private const int MaxNameLength = 100;
    private readonly DataBaseContext _db;

    public DictionaryService(DataBaseContext db)
    {
        _db = db;
    }

    public async Task<ReferenceDataDTO> GetBootstrapDataAsync()
    {
        var sources = await _db.Sources.AsNoTracking().OrderBy(x => x.Id).Select(x => new DictionaryDTO(x.Id, x.Name)).ToListAsync();
        var cities = await _db.Cities.AsNoTracking().OrderBy(x => x.Name).Select(x => new DictionaryDTO(x.Id, x.Name)).ToListAsync();
        var educations = await _db.Educations.AsNoTracking().OrderBy(x => x.Id).Select(x => new DictionaryDTO(x.Id, x.Name)).ToListAsync();
        var positions = await _db.Positions.AsNoTracking().OrderBy(x => x.Name).Select(x => new DictionaryDTO(x.Id, x.Name)).ToListAsync();
        var skills = await _db.Skills.AsNoTracking().OrderBy(x => x.Name).Select(x => new DictionaryDTO(x.Id, x.Name)).ToListAsync();
        var vacancyStatuses = await _db.VacancyStatuses.AsNoTracking().OrderBy(x => x.Id).Select(x => new DictionaryDTO(x.Id, x.Name)).ToListAsync();
        var parseJobStatuses = await _db.ParseJobStatuses.AsNoTracking().OrderBy(x => x.Id).Select(x => new DictionaryDTO(x.Id, x.Name)).ToListAsync();
        var resumeContentTypes = await _db.ResumeContentTypes.AsNoTracking().OrderBy(x => x.Id).Select(x => new DictionaryDTO(x.Id, x.Name)).ToListAsync();
        var roles = await _db.Roles.AsNoTracking().OrderBy(x => x.Id).Select(x => new DictionaryDTO(x.Id, x.Name)).ToListAsync();

        return new ReferenceDataDTO(
            sources,
            cities,
            educations,
            positions,
            skills,
            vacancyStatuses,
            parseJobStatuses,
            resumeContentTypes,
            roles
        );
    }

    public Task<List<DictionaryDTO>> GetCitiesAsync(string? search = null) =>
        GetListAsync(_db.Cities, search, c => new DictionaryDTO(c.Id, c.Name));

    public Task<(bool Success, string? Error, DictionaryDTO? Item)> AddCityAsync(string name) =>
        AddEntityAsync(
            _db.Cities,
            name,
            "Название города не может быть пустым",
            cleanName => new City { Name = cleanName },
            c => new DictionaryDTO(c.Id, c.Name));

    public Task<(bool Success, string? Error, DictionaryDTO? Item)> UpdateCityAsync(int id, string name) =>
        UpdateEntityAsync(
            _db.Cities,
            id,
            name,
            "Город не найден",
            "Название города не может быть пустым",
            "Город с таким названием уже существует",
            (c, cleanName) => c.Name = cleanName,
            c => new DictionaryDTO(c.Id, c.Name));

    public Task<(bool Success, string? Error)> DeleteCityAsync(int id) =>
        DeleteEntityAsync(_db.Cities, id, "Город не найден", "Невозможно удалить город, так как он используется");

    public Task<List<DictionaryDTO>> GetSkillsAsync(string? search = null) =>
        GetListAsync(_db.Skills, search, s => new DictionaryDTO(s.Id, s.Name));

    public Task<(bool Success, string? Error, DictionaryDTO? Item)> AddSkillAsync(string name) =>
        AddEntityAsync(
            _db.Skills,
            name,
            "Название навыка не может быть пустым",
            cleanName => new Skill { Name = cleanName },
            s => new DictionaryDTO(s.Id, s.Name));

    public Task<(bool Success, string? Error, DictionaryDTO? Item)> UpdateSkillAsync(int id, string name) =>
        UpdateEntityAsync(
            _db.Skills,
            id,
            name,
            "Навык не найден",
            "Название навыка не может быть пустым",
            "Навык с таким названием уже существует",
            (s, cleanName) => s.Name = cleanName,
            s => new DictionaryDTO(s.Id, s.Name));

    public async Task<(bool Success, string? Error)> DeleteSkillAsync(int id)
    {
        var isUsed = await _db.CandidateSkills.AnyAsync(cs => cs.SkillId == id)
                     || await _db.VacancySkills.AnyAsync(vs => vs.SkillId == id);
        if (isUsed)
            return (false, "Невозможно удалить навык, так как он привязан к кандидатам или вакансиям");

        return await DeleteEntityAsync(_db.Skills, id, "Навык не найден", "Невозможно удалить навык, так как он используется");
    }

    public Task<List<DictionaryDTO>> GetPositionsAsync(string? search = null) =>
        GetListAsync(_db.Positions, search, p => new DictionaryDTO(p.Id, p.Name));

    public Task<(bool Success, string? Error, DictionaryDTO? Item)> AddPositionAsync(string name) =>
        AddEntityAsync(
            _db.Positions,
            name,
            "Название должности не может быть пустым",
            cleanName => new Position { Name = cleanName },
            p => new DictionaryDTO(p.Id, p.Name));

    public Task<(bool Success, string? Error, DictionaryDTO? Item)> UpdatePositionAsync(int id, string name) =>
        UpdateEntityAsync(
            _db.Positions,
            id,
            name,
            "Должность не найдена",
            "Название должности не может быть пустым",
            "Должность с таким названием уже существует",
            (p, cleanName) => p.Name = cleanName,
            p => new DictionaryDTO(p.Id, p.Name));

    public Task<(bool Success, string? Error)> DeletePositionAsync(int id) =>
        DeleteEntityAsync(_db.Positions, id, "Должность не найдена", "Невозможно удалить должность, так как она используется");

    private static async Task<List<DictionaryDTO>> GetListAsync<TEntity>(
        DbSet<TEntity> set,
        string? search,
        Func<TEntity, DictionaryDTO> toDto) where TEntity : class
    {
        var query = set.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim().ToLower();
            query = query.Where(e => EF.Property<string>(e, "Name").ToLower().Contains(s));
        }

        var items = await query
            .OrderBy(e => EF.Property<string>(e, "Name"))
            .ToListAsync();

        return items.Select(toDto).ToList();
    }

    private async Task<(bool Success, string? Error, DictionaryDTO? Item)> AddEntityAsync<TEntity>(
        DbSet<TEntity> set,
        string? name,
        string emptyError,
        Func<string, TEntity> createEntity,
        Func<TEntity, DictionaryDTO> toDto) where TEntity : class
    {
        if (string.IsNullOrWhiteSpace(name))
            return (false, emptyError, null);

        var cleanName = name.Trim();
        if (cleanName.Length > MaxNameLength)
            return (false, $"Название не должно превышать {MaxNameLength} символов", null);

        var normalized = cleanName.ToLower();
        var existing = await set.FirstOrDefaultAsync(e => EF.Property<string>(e, "Name").ToLower() == normalized);
        if (existing != null)
            return (true, null, toDto(existing));

        var entity = createEntity(cleanName);
        set.Add(entity);
        await _db.SaveChangesAsync();

        return (true, null, toDto(entity));
    }

    private async Task<(bool Success, string? Error, DictionaryDTO? Item)> UpdateEntityAsync<TEntity>(
        DbSet<TEntity> set,
        int id,
        string? name,
        string notFoundError,
        string emptyError,
        string duplicateError,
        Action<TEntity, string> setName,
        Func<TEntity, DictionaryDTO> toDto) where TEntity : class
    {
        if (string.IsNullOrWhiteSpace(name))
            return (false, emptyError, null);

        var cleanName = name.Trim();
        if (cleanName.Length > MaxNameLength)
            return (false, $"Название не должно превышать {MaxNameLength} символов", null);

        var item = await set.FindAsync(id);
        if (item == null)
            return (false, notFoundError, null);

        var normalized = cleanName.ToLower();
        var duplicateExists = await set.AnyAsync(e =>
            EF.Property<int>(e, "Id") != id &&
            EF.Property<string>(e, "Name").ToLower() == normalized);

        if (duplicateExists)
            return (false, duplicateError, null);

        setName(item, cleanName);
        await _db.SaveChangesAsync();

        return (true, null, toDto(item));
    }

    private async Task<(bool Success, string? Error)> DeleteEntityAsync<TEntity>(
        DbSet<TEntity> set,
        int id,
        string notFoundError,
        string inUseError) where TEntity : class
    {
        var item = await set.FindAsync(id);
        if (item == null)
            return (false, notFoundError);

        set.Remove(item);
        try
        {
            await _db.SaveChangesAsync();
            return (true, null);
        }
        catch (DbUpdateException)
        {
            return (false, inUseError);
        }
    }
}
