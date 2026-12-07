using Api.DTOs;
using Api.Models;
using Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Api.Controllers;

[ApiController]
[Authorize]
[Produces("application/json")]
public class ProofsController : ControllerBase
{
    private static readonly HashSet<string> AllowedImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".webp", ".gif"
    };

    private readonly AppDbContext _db;
    private readonly PatientAccessService _accessService;
    private readonly IWebHostEnvironment _env;

    public ProofsController(AppDbContext db, PatientAccessService accessService, IWebHostEnvironment env)
    {
        _db = db;
        _accessService = accessService;
        _env = env;
    }

    /// <summary>
    /// Uploads an image file for dose proof and returns its stored URL path.
    /// </summary>
    [HttpPost("api/proofs/upload")]
    [Authorize(Roles = "Patient,Doctor")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(10 * 1024 * 1024)]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> UploadProofPhoto(IFormFile? file)
    {
        if (file == null || file.Length == 0)
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "No file uploaded",
                Detail = "Select an image file to upload."
            });
        }

        const long maxFileSizeBytes = 5 * 1024 * 1024;
        if (file.Length > maxFileSizeBytes)
        {
            return UnprocessableEntity(new ProblemDetails
            {
                Status = StatusCodes.Status422UnprocessableEntity,
                Title = "File too large",
                Detail = "Proof photo must be 5 MB or smaller."
            });
        }

        var ext = Path.GetExtension(file.FileName);
        if (string.IsNullOrWhiteSpace(ext) ||
            !AllowedImageExtensions.Contains(ext) ||
            string.IsNullOrWhiteSpace(file.ContentType) ||
            !file.ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
        {
            return UnprocessableEntity(new ProblemDetails
            {
                Status = StatusCodes.Status422UnprocessableEntity,
                Title = "Unsupported file type",
                Detail = "Proof photo must be a JPG, PNG, WebP, or GIF image."
            });
        }

        var proofsDir = Path.Combine(_env.ContentRootPath, "uploads", "proofs");
        Directory.CreateDirectory(proofsDir);

        var fileName = $"{Guid.NewGuid():N}{ext.ToLowerInvariant()}";
        var fullPath = Path.Combine(proofsDir, fileName);

        await using (var stream = System.IO.File.Create(fullPath))
        {
            await file.CopyToAsync(stream);
        }

        var url = $"/uploads/proofs/{fileName}";
        return Created(url, new
        {
            url,
            fileName,
            size = file.Length
        });
    }

    /// <summary>
    /// Lists medication photo proofs with pagination and hypermedia.
    /// </summary>
    [HttpGet("api/proofs")]
    [ProducesResponseType(typeof(PagedResponse<ProofDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedResponse<ProofDto>>> GetProofs(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10)
    {
        if (page < 1 || pageSize < 1 || pageSize > 100)
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Invalid pagination parameters",
                Detail = "Page must be >= 1 and pageSize must be between 1 and 100."
            });
        }

        var adherencePatientIds = await _accessService.GetAdherencePatientIdsAsync(User);

        var query = _db.Proofs
            .Include(p => p.Action).ThenInclude(a => a.CourseOfTreatment).ThenInclude(t => t.Condition)
            .Where(p => adherencePatientIds.Contains(p.Action.CourseOfTreatment.Condition.PatientId))
            .AsQueryable();

        var totalCount = await query.CountAsync();
        var items = await query
            .OrderBy(p => p.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        var dtos = items.Select(MapToDto).ToList();
        return Ok(HypermediaService.CreatePagedResponse(Response, dtos, page, pageSize, totalCount, "/api/proofs"));
    }

    /// <summary>
    /// Retrieves a Proof by its ID or by Action ID.
    /// </summary>
    [HttpGet("api/proofs/{proofId:int}")]
    [ProducesResponseType(typeof(ProofDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ProofDto>> GetProof(int proofId)
    {
        var proof = await _db.Proofs
            .Include(p => p.Action).ThenInclude(a => a.CourseOfTreatment).ThenInclude(t => t.Condition)
            .FirstOrDefaultAsync(p => p.Id == proofId);

        if (proof == null)
        {
            return NotFound(new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "Proof not found",
                Detail = $"Proof with ID {proofId} was not found."
            });
        }

        if (!await _accessService.CanViewPatientAdherenceAsync(User, proof.Action.CourseOfTreatment.Condition.PatientId))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Status = StatusCodes.Status403Forbidden,
                Title = "Access denied",
                Detail = "You are not authorized to view this medication proof."
            });
        }

        return Ok(MapToDto(proof));
    }

    [HttpGet("api/actions/{actionId:int}/proof")]
    [ProducesResponseType(typeof(ProofDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ProofDto>> GetProofByAction(int actionId)
    {
        var proof = await _db.Proofs
            .Include(p => p.Action).ThenInclude(a => a.CourseOfTreatment).ThenInclude(t => t.Condition)
            .FirstOrDefaultAsync(p => p.ActionId == actionId);

        if (proof == null)
        {
            return NotFound(new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "Proof not found",
                Detail = $"No photo proof found for Action {actionId}."
            });
        }

        if (!await _accessService.CanViewPatientAdherenceAsync(User, proof.Action.CourseOfTreatment.Condition.PatientId))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Status = StatusCodes.Status403Forbidden,
                Title = "Access denied",
                Detail = "You are not authorized to view this medication proof."
            });
        }

        return Ok(MapToDto(proof));
    }

    /// <summary>
    /// Uploads/registers a photo Proof for a Medication Action and marks the Action as completed.
    /// </summary>
    [HttpPost("api/proofs")]
    [HttpPost("api/actions/{actionId:int}/proof")]
    [ProducesResponseType(typeof(ProofDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<ProofDto>> CreateProof(
        [FromBody] CreateProofRequest request,
        [FromRoute] int? actionId = null)
    {
        var targetActionId = actionId ?? request.ActionId;
        if (!targetActionId.HasValue || targetActionId.Value <= 0)
        {
            return UnprocessableEntity(new ProblemDetails
            {
                Status = StatusCodes.Status422UnprocessableEntity,
                Title = "Missing ActionId",
                Detail = "Provide a valid ActionId in the URL route or request body."
            });
        }

        var action = await _db.Actions
            .Include(a => a.CourseOfTreatment).ThenInclude(t => t.Condition)
            .Include(a => a.Proof)
            .Include(a => a.Reminders)
            .FirstOrDefaultAsync(a => a.Id == targetActionId.Value);

        if (action == null)
        {
            return NotFound(new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "Action not found",
                Detail = $"Action with ID {targetActionId.Value} was not found."
            });
        }

        if (!await _accessService.CanCompleteOrProofActionAsync(User, action.CourseOfTreatment.Condition.PatientId))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Status = StatusCodes.Status403Forbidden,
                Title = "Access denied",
                Detail = "Only the patient, their assigned doctor, or an administrator can upload photo proof."
            });
        }

        if (action.Proof != null)
        {
            return Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "Proof already exists",
                Detail = $"Action {action.Id} already has a photo proof attached. Use PUT to update it."
            });
        }

        var proof = new ProofEntity
        {
            ActionId = action.Id,
            FotoProof = request.FotoProof.Trim()
        };

        action.Completed = true;
        foreach (var r in action.Reminders.Where(r => !r.IsSent && !r.IsCancelled))
        {
            r.IsCancelled = true;
        }

        _db.Proofs.Add(proof);
        await _db.SaveChangesAsync();

        return CreatedAtAction(nameof(GetProof), new { proofId = proof.Id }, MapToDto(proof));
    }

    /// <summary>
    /// Updates an existing Proof URL.
    /// </summary>
    [HttpPut("api/proofs/{proofId:int}")]
    [ProducesResponseType(typeof(ProofDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ProofDto>> UpdateProof(int proofId, [FromBody] UpdateProofRequest request)
    {
        var proof = await _db.Proofs
            .Include(p => p.Action).ThenInclude(a => a.CourseOfTreatment).ThenInclude(t => t.Condition)
            .FirstOrDefaultAsync(p => p.Id == proofId);

        if (proof == null)
        {
            return NotFound(new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "Proof not found",
                Detail = $"Proof with ID {proofId} was not found."
            });
        }

        if (!await _accessService.CanCompleteOrProofActionAsync(User, proof.Action.CourseOfTreatment.Condition.PatientId))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Status = StatusCodes.Status403Forbidden,
                Title = "Access denied",
                Detail = "Only the patient, their assigned doctor, or an administrator can update this proof."
            });
        }

        proof.FotoProof = request.FotoProof.Trim();
        await _db.SaveChangesAsync();

        return Ok(MapToDto(proof));
    }

    /// <summary>
    /// Deletes a Proof record.
    /// </summary>
    [HttpDelete("api/proofs/{proofId:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteProof(int proofId)
    {
        var proof = await _db.Proofs
            .Include(p => p.Action).ThenInclude(a => a.CourseOfTreatment).ThenInclude(t => t.Condition)
            .FirstOrDefaultAsync(p => p.Id == proofId);

        if (proof == null)
        {
            return NotFound(new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "Proof not found",
                Detail = $"Proof with ID {proofId} was not found."
            });
        }

        if (!await _accessService.CanCompleteOrProofActionAsync(User, proof.Action.CourseOfTreatment.Condition.PatientId))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Status = StatusCodes.Status403Forbidden,
                Title = "Access denied",
                Detail = "Only the patient, their assigned doctor, or an administrator can delete this proof."
            });
        }

        _db.Proofs.Remove(proof);
        await _db.SaveChangesAsync();
        return NoContent();
    }

    private static ProofDto MapToDto(ProofEntity p) => new()
    {
        Id = p.Id,
        ActionId = p.ActionId,
        FotoProof = p.FotoProof,
        Links = HypermediaService.ForProof(p.Id, p.ActionId)
    };
}
