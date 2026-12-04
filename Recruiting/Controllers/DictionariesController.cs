using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Recruiting.Interfaces;
using Recruiting.Shared.DTOs;

namespace Recruiting.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class DictionariesController : ControllerBase
{
    private readonly IDictionaryService _dictionaryService;

    public DictionariesController(IDictionaryService dictionaryService)
    {
        _dictionaryService = dictionaryService;
    }

    /// <summary>
    /// Главный метод: отдает все справочники сразу за один запрос.
    /// </summary>
    [HttpGet("bootstrap")]
    public async Task<IActionResult> GetBootstrap() => Ok(await _dictionaryService.GetBootstrapDataAsync());

    [HttpGet("cities")]
    public async Task<IActionResult> GetCities([FromQuery] string? search) => Ok(await _dictionaryService.GetCitiesAsync(search));

    [HttpPost("cities")]
    public async Task<IActionResult> AddCity([FromBody] CreateDictionaryItemRequest request) => ToItemResult(await _dictionaryService.AddCityAsync(request.Name), "INVALID_CITY", "Ошибка добавления города");

    [HttpPut("cities/{id:int}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> UpdateCity(int id, [FromBody] UpdateDictionaryItemRequest request) => ToItemResult(await _dictionaryService.UpdateCityAsync(id, request.Name), "UPDATE_FAILED", "Ошибка обновления города");

    [HttpDelete("cities/{id:int}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> DeleteCity(int id) => ToDeleteResult(await _dictionaryService.DeleteCityAsync(id), "Город удален", "Ошибка удаления города");

    [HttpGet("skills")]
    public async Task<IActionResult> GetSkills([FromQuery] string? search) => Ok(await _dictionaryService.GetSkillsAsync(search));

    [HttpPost("skills")]
    public async Task<IActionResult> AddSkill([FromBody] CreateDictionaryItemRequest request) => ToItemResult(await _dictionaryService.AddSkillAsync(request.Name),"INVALID_SKILL", "Ошибка добавления навыка");

    [HttpPut("skills/{id:int}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> UpdateSkill(int id, [FromBody] UpdateDictionaryItemRequest request) => ToItemResult(await _dictionaryService.UpdateSkillAsync(id, request.Name), "UPDATE_FAILED", "Ошибка обновления навыка");

    [HttpDelete("skills/{id:int}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> DeleteSkill(int id) => ToDeleteResult(await _dictionaryService.DeleteSkillAsync(id), "Навык удален", "Ошибка удаления навыка");

    [HttpGet("positions")]
    public async Task<IActionResult> GetPositions([FromQuery] string? search) => Ok(await _dictionaryService.GetPositionsAsync(search));

    [HttpPost("positions")]
    public async Task<IActionResult> AddPosition([FromBody] CreateDictionaryItemRequest request) => ToItemResult(await _dictionaryService.AddPositionAsync(request.Name), "INVALID_POSITION", "Ошибка добавления должности");

    [HttpPut("positions/{id:int}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> UpdatePosition(int id, [FromBody] UpdateDictionaryItemRequest request) => ToItemResult(await _dictionaryService.UpdatePositionAsync(id, request.Name), "UPDATE_FAILED", "Ошибка обновления должности");

    [HttpDelete("positions/{id:int}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> DeletePosition(int id) => ToDeleteResult(await _dictionaryService.DeletePositionAsync(id), "Должность удалена", "Ошибка удаления должности");

    private IActionResult ToItemResult((bool Success, string? Error, DictionaryDTO? Item) result,string errorCode,string fallbackError)
    {
        if (result.Success) return Ok(result.Item);
        var message = result.Error ?? fallbackError;
        if (message.Contains("не найден", StringComparison.OrdinalIgnoreCase)) return NotFound(new ApiError("NOT_FOUND", message));
        return BadRequest(new ApiError(errorCode, message));
    }

    private IActionResult ToDeleteResult((bool Success, string? Error) result, string successMessage, string fallbackError)
    {
        if (result.Success) return Ok(new OperationResult(true, successMessage));
        var message = result.Error ?? fallbackError;
        if (message.Contains("не найден", StringComparison.OrdinalIgnoreCase)) return NotFound(new ApiError("NOT_FOUND", message));
        return BadRequest(new ApiError("DELETE_FAILED", message));
    }
}