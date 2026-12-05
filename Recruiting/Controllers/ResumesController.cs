using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Recruiting.Interfaces;
using Recruiting.Shared.DTOs;

namespace Recruiting.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class ResumesController(IResumeService resumeService) : ControllerBase
{
    private const long MaxFileSizeBytes = 10 * 1024 * 1024; // 10 MB

    [HttpPost("upload")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(MaxFileSizeBytes)]
    public async Task<ActionResult<UploadResumeResponse>> Upload(
        IFormFile? file,
        [FromQuery] int? vacancyId,
        CancellationToken ct)
    {
        if (file is null || file.Length == 0)
            return BadRequest(new ApiError("EMPTY_FILE", "Файл резюме не выбран или пуст"));

        try
        {
            var result = await resumeService.UploadResumeAsync(file, vacancyId, ct);
            return Ok(result);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new ApiError("INVALID_FILE", ex.Message));
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new ApiError("VACANCY_NOT_FOUND", ex.Message));
        }
        catch (UnauthorizedAccessException ex)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ApiError("FORBIDDEN", ex.Message));
        }
    }

    [HttpPost("{id:int}/retry")]
    public async Task<ActionResult<UploadResumeResponse>> Retry(int id, CancellationToken ct)
    {
        try
        {
            var result = await resumeService.RetryParseAsync(id, ct);
            return Ok(result);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new ApiError("INVALID_RETRY_STATE", ex.Message));
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new ApiError("RESUME_NOT_FOUND", ex.Message));
        }
        catch (UnauthorizedAccessException ex)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ApiError("FORBIDDEN", ex.Message));
        }
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<ResumeFileDTO>> GetById(int id, CancellationToken ct)
    {
        var file = await resumeService.GetByIdAsync(id, ct);
        if (file is null)
            return NotFound(new ApiError("RESUME_NOT_FOUND", "Файл резюме не найден"));

        return Ok(file);
    }

    [HttpGet("{id:int}/download")]
    public async Task<IActionResult> Download(int id, CancellationToken ct)
    {
        try
        {
            var (stream, contentType, fileName) = await resumeService.DownloadResumeFileAsync(id, ct);
            return File(stream, contentType, fileName);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new ApiError("RESUME_NOT_FOUND", ex.Message));
        }
    }

    [HttpGet("stats")]
    public async Task<ActionResult<ResumeQueueStatsDTO>> GetStats(CancellationToken ct)
    {
        var stats = await resumeService.GetQueueStatsAsync(ct);
        return Ok(stats);
    }
}