using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Recruiting.Interfaces;
using Recruiting.Shared.DTOs;

namespace Recruiting.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class ActivityLogsController : ControllerBase
{
    private readonly IActivityLogService _activityLogService;
    private readonly ICandidateService _candidateService;

    public ActivityLogsController(
        IActivityLogService activityLogService,
        ICandidateService candidateService)
    {
        _activityLogService = activityLogService;
        _candidateService = candidateService;
    }

    [HttpGet]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<PagedResult<ActivityLogDTO>>> GetAll(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);

        var result = await _activityLogService.GetLogsAsync(
            new ActivityLogFilter(null, null, null, null, null, page, pageSize),
            ct);

        return Ok(result);
    }

    [HttpPost("contact")]
    public async Task<IActionResult> LogContact(
        [FromBody] LogContactRequest request,
        CancellationToken ct = default)
    {
        var channel = request.Channel?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(channel))
            return BadRequest(new ApiError("VALIDATION_ERROR", "Укажите канал связи"));

        var candidate = await _candidateService.GetCandidateByIdAsync(request.CandidateId);
        if (candidate is null)
            return NotFound(new ApiError("NOT_FOUND", "Кандидат не найден"));

        await _activityLogService.LogAsync(
            $"Связь с кандидатом ({channel})",
            "Candidate",
            request.CandidateId,
            request.Details?.Trim(),
            ct: ct);

        return Ok();
    }
}