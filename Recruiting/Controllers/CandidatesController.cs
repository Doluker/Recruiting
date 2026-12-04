using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Recruiting.Interfaces;
using Recruiting.Shared.DTOs;

namespace Recruiting.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class CandidatesController : ControllerBase
{
    private readonly ICandidateService _candidateService;

    public CandidatesController(ICandidateService candidateService)
    {
        _candidateService = candidateService;
    }

    [HttpGet]
    public async Task<ActionResult<PagedResult<CandidateDTO>>> GetAll([FromQuery] CandidateFilter filter)
    {
        var result = await _candidateService.GetCandidatesAsync(filter);
        return Ok(result);
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<CandidateDTO>> GetById(int id)
    {
        var candidate = await _candidateService.GetCandidateByIdAsync(id);
        if (candidate is null)
            return NotFound(new ApiError("NOT_FOUND", "Кандидат не найден или нет прав доступа"));

        return Ok(candidate);
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var (success, error) = await _candidateService.DeleteCandidateAsync(id);
        if (!success)
            return BadRequest(new ApiError("DELETE_FAILED", error ?? "Ошибка удаления кандидата"));

        return Ok(new OperationResult(true, "Кандидат удалён", id));
    }
}
