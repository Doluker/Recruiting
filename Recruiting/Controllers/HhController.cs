using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Recruiting.Interfaces;
using Recruiting.Shared.DTOs;

namespace Recruiting.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class HhController : ControllerBase
{
    private readonly IHhService _hhService;

    public HhController(IHhService hhService)
    {
        _hhService = hhService;
    }

    [HttpGet("status")]
    public async Task<ActionResult<HhStatusDTO>> GetStatus(CancellationToken ct)
    {
        var status = await _hhService.GetStatusAsync(ct);
        return Ok(status);
    }

    [HttpPost("sync")]
    public async Task<ActionResult<HhSyncResultDTO>> Sync(CancellationToken ct)
    {
        var result = await _hhService.SyncAsync(ct);
        return Ok(result);
    }

    [HttpGet("public-vacancies")]
    public async Task<ActionResult<HhPublicVacancySearchResult>> SearchPublicVacancies(
        [FromQuery] string? query,
        [FromQuery] int page = 1,
        [FromQuery] int perPage = 10,
        CancellationToken ct = default)
    {
        var result = await _hhService.SearchPublicVacanciesAsync(query ?? string.Empty, page, perPage, ct);
        return Ok(result);
    }

    [HttpPost("public-vacancies/{hhVacancyId}/import")]
    public async Task<IActionResult> ImportPublicVacancy(string hhVacancyId, CancellationToken ct)
    {
        var (success, error, vacancyId) = await _hhService.ImportPublicVacancyAsync(hhVacancyId, ct);
        if (!success)
            return BadRequest(new ApiError("HH_IMPORT_FAILED", error ?? "Не удалось импортировать вакансию с hh.ru"));
        return Ok(new OperationResult(true, "Вакансия импортирована с hh.ru", vacancyId));
    }

    [HttpGet("oauth/url")]
    public IActionResult GetOAuthUrl()
    {
        var (success, url, error) = _hhService.GetOAuthAuthorizeUrl(isLoginFlow: false);
        if (!success || string.IsNullOrWhiteSpace(url))
            return BadRequest(new ApiError("HH_OAUTH_NOT_CONFIGURED", error ?? "OAuth hh.ru не настроен"));
        return Ok(new { url });
    }

    [HttpGet("oauth/login-url")]
    [AllowAnonymous]
    public IActionResult GetOAuthLoginUrl()
    {
        var (success, url, error) = _hhService.GetOAuthAuthorizeUrl(isLoginFlow: true);
        if (!success || string.IsNullOrWhiteSpace(url))
            return BadRequest(new ApiError("HH_OAUTH_NOT_CONFIGURED", error ?? "OAuth hh.ru не настроен"));
        return Ok(new { url });
    }

    [HttpGet("oauth/callback")]
    [AllowAnonymous]
    public async Task<IActionResult> OAuthCallback(
        [FromQuery] string? code,
        [FromQuery] string? state,
        [FromQuery] string? error,
        CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(error) || string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(state))
        {
            return Redirect($"/settings?hh=error&reason={Uri.EscapeDataString(error ?? "access_denied")}");
        }

        var (success, isLoginFlow, redirectPath, errMsg) = await _hhService.HandleOAuthCallbackAsync(code, state, ct);
        if (!success)
        {
            var errTarget = isLoginFlow ? "/login" : "/settings";
            return Redirect($"{errTarget}?hh=error&reason={Uri.EscapeDataString(errMsg ?? "token_exchange_failed")}");
        }

        return Redirect(redirectPath ?? (isLoginFlow ? "/workspace" : "/settings?hh=connected"));
    }
}
