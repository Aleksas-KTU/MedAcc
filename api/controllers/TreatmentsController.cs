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
public class TreatmentsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly PatientAccessService _accessService;

    public TreatmentsController(AppDbContext db, PatientAccessService accessService)
    {
        _db = db;
        _accessService = accessService;
    }

    /// <summary>
    /// Lists courses of treatment with pagination, filtering (status, isProofRequired, search), and hypermedia.
    /// Supports /api/treatments, /api/conditions/{conditionId}/treatments, and /api/patients/{patientId}/conditions/{conditionId}/treatments.
    /// </summary>
    [HttpGet("api/treatments")]
    [HttpGet("api/conditions/{conditionId:int}/treatments")]
    [HttpGet("api/patients/{patientId:int}/conditions/{conditionId:int}/treatments")]
    [ProducesResponseType(typeof(PagedResponse<TreatmentDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PagedResponse<TreatmentDto>>> GetTreatments(
        [FromRoute] int? patientId = null,
        [FromRoute] int? conditionId = null,
        [FromQuery] int? filterConditionId = null,
        [FromQuery] string? status = null,
        [FromQuery] bool? isProofRequired = null,
        [FromQuery] string? search = null,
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

        StatusEnum? parsedStatus = null;
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!Enum.TryParse<StatusEnum>(status, true, out var st))
            {
                return BadRequest(new ProblemDetails
                {
                    Status = StatusCodes.Status400BadRequest,
                    Title = "Invalid status filter",
                    Detail = "Status must be either 'Active' or 'Resolved'."
                });
            }
            parsedStatus = st;
        }

        var targetConditionId = conditionId ?? filterConditionId;
        if (targetConditionId.HasValue)
        {
            var condition = await _db.Conditions.FirstOrDefaultAsync(c => c.Id == targetConditionId.Value);
            if (condition == null || (patientId.HasValue && condition.PatientId != patientId.Value))
            {
                return NotFound(new ProblemDetails
                {
                    Status = StatusCodes.Status404NotFound,
                    Title = "Condition not found in hierarchy",
                    Detail = patientId.HasValue
                        ? $"Condition {targetConditionId.Value} was not found under Patient {patientId.Value}."
                        : $"Condition with ID {targetConditionId.Value} was not found."
                });
            }

            if (!await _accessService.CanViewPatientClinicalDataAsync(User, condition.PatientId))
            {
                return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
                {
                    Status = StatusCodes.Status403Forbidden,
                    Title = "Access denied",
                    Detail = "You are not authorized to view treatments for this patient."
                });
            }
        }

        var clinicalPatientIds = await _accessService.GetClinicalPatientIdsAsync(User);

        var query = _db.CoursesOfTreatment
            .Include(t => t.Condition)
            .Include(t => t.Actions)
            .AsQueryable();

        if (targetConditionId.HasValue)
        {
            query = query.Where(t => t.ConditionId == targetConditionId.Value);
        }
        else
        {
            query = query.Where(t => clinicalPatientIds.Contains(t.Condition.PatientId));
        }

        if (parsedStatus.HasValue)
        {
            query = query.Where(t => t.Status == parsedStatus.Value);
        }

        if (isProofRequired.HasValue)
        {
            query = query.Where(t => t.IsProofRequired == isProofRequired.Value);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(t =>
                t.Name.ToLower().Contains(term) ||
                (t.Note != null && t.Note.ToLower().Contains(term)));
        }

        var totalCount = await query.CountAsync();
        var items = await query
            .OrderBy(t => t.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        var dtos = items.Select(MapToDto).ToList();
        var basePath = patientId.HasValue && conditionId.HasValue
            ? $"/api/patients/{patientId.Value}/conditions/{conditionId.Value}/treatments"
            : conditionId.HasValue
                ? $"/api/conditions/{conditionId.Value}/treatments"
                : "/api/treatments";

        return Ok(HypermediaService.CreatePagedResponse(Response, dtos, page, pageSize, totalCount, basePath));
    }

    /// <summary>
    /// Retrieves a single Course of Treatment by ID (supports flat and hierarchical URLs).
    /// </summary>
    [HttpGet("api/treatments/{treatmentId:int}")]
    [HttpGet("api/conditions/{conditionId:int}/treatments/{treatmentId:int}")]
    [HttpGet("api/patients/{patientId:int}/conditions/{conditionId:int}/treatments/{treatmentId:int}")]
    [ProducesResponseType(typeof(TreatmentDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TreatmentDto>> GetTreatment(
        int treatmentId,
        [FromRoute] int? conditionId = null,
        [FromRoute] int? patientId = null)
    {
        var treatment = await _db.CoursesOfTreatment
            .Include(t => t.Condition)
            .Include(t => t.Actions)
            .FirstOrDefaultAsync(t => t.Id == treatmentId);

        if (treatment == null ||
            (conditionId.HasValue && treatment.ConditionId != conditionId.Value) ||
            (patientId.HasValue && treatment.Condition.PatientId != patientId.Value))
        {
            return NotFound(new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "Course of treatment not found",
                Detail = conditionId.HasValue
                    ? $"Treatment {treatmentId} was not found under Condition {conditionId.Value}."
                    : $"Treatment with ID {treatmentId} was not found."
            });
        }

        if (!await _accessService.CanViewPatientClinicalDataAsync(User, treatment.Condition.PatientId))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Status = StatusCodes.Status403Forbidden,
                Title = "Access denied",
                Detail = "You are not authorized to view this course of treatment."
            });
        }

        return Ok(MapToDto(treatment));
    }

    /// <summary>
    /// Creates a new Course of Treatment under a Condition. Restricted to assigned Doctor.
    /// </summary>
    [HttpPost("api/treatments")]
    [HttpPost("api/conditions/{conditionId:int}/treatments")]
    [HttpPost("api/patients/{patientId:int}/conditions/{conditionId:int}/treatments")]
    [Authorize(Roles = AppRoles.Doctor)]
    [ProducesResponseType(typeof(TreatmentDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<TreatmentDto>> CreateTreatment(
        [FromBody] CreateTreatmentRequest request,
        [FromRoute] int? conditionId = null,
        [FromRoute] int? patientId = null)
    {
        var targetConditionId = conditionId ?? request.ConditionId;
        if (!targetConditionId.HasValue || targetConditionId.Value <= 0)
        {
            return UnprocessableEntity(new ProblemDetails
            {
                Status = StatusCodes.Status422UnprocessableEntity,
                Title = "Missing ConditionId",
                Detail = "Provide a valid ConditionId in the URL route or request body."
            });
        }

        if (request.EndDate.HasValue && request.StartDate.HasValue && request.EndDate.Value < request.StartDate.Value)
        {
            return UnprocessableEntity(new ProblemDetails
            {
                Status = StatusCodes.Status422UnprocessableEntity,
                Title = "Invalid date range",
                Detail = "EndDate cannot be earlier than StartDate."
            });
        }

        var condition = await _db.Conditions.FirstOrDefaultAsync(c => c.Id == targetConditionId.Value);
        if (condition == null || (patientId.HasValue && condition.PatientId != patientId.Value))
        {
            return NotFound(new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "Condition not found",
                Detail = $"Condition with ID {targetConditionId.Value} was not found."
            });
        }

        if (!await _accessService.CanManagePatientClinicalDataAsync(User, condition.PatientId))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Status = StatusCodes.Status403Forbidden,
                Title = "Access denied",
                Detail = "Only an assigned doctor or administrator can create a course of treatment for this patient."
            });
        }

        var treatment = new CourseOfTreatmentEntity
        {
            ConditionId = condition.Id,
            Name = request.Name.Trim(),
            Note = request.Note?.Trim(),
            Status = request.Status,
            StartDate = request.StartDate!.Value,
            EndDate = request.EndDate,
            IsProofRequired = request.IsProofRequired
        };

        _db.CoursesOfTreatment.Add(treatment);
        await _db.SaveChangesAsync();

        treatment.Condition = condition;
        return CreatedAtAction(nameof(GetTreatment), new { treatmentId = treatment.Id }, MapToDto(treatment));
    }

    /// <summary>
    /// Updates an existing Course of Treatment. Restricted to assigned Doctor.
    /// </summary>
    [HttpPut("api/treatments/{treatmentId:int}")]
    [HttpPut("api/conditions/{conditionId:int}/treatments/{treatmentId:int}")]
    [HttpPut("api/patients/{patientId:int}/conditions/{conditionId:int}/treatments/{treatmentId:int}")]
    [Authorize(Roles = AppRoles.Doctor)]
    [ProducesResponseType(typeof(TreatmentDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<TreatmentDto>> UpdateTreatment(
        int treatmentId,
        [FromBody] UpdateTreatmentRequest request,
        [FromRoute] int? conditionId = null,
        [FromRoute] int? patientId = null)
    {
        if (request.EndDate.HasValue && request.StartDate.HasValue && request.EndDate.Value < request.StartDate.Value)
        {
            return UnprocessableEntity(new ProblemDetails
            {
                Status = StatusCodes.Status422UnprocessableEntity,
                Title = "Invalid date range",
                Detail = "EndDate cannot be earlier than StartDate."
            });
        }

        var treatment = await _db.CoursesOfTreatment
            .Include(t => t.Condition)
            .Include(t => t.Actions)
            .FirstOrDefaultAsync(t => t.Id == treatmentId);

        if (treatment == null ||
            (conditionId.HasValue && treatment.ConditionId != conditionId.Value) ||
            (patientId.HasValue && treatment.Condition.PatientId != patientId.Value))
        {
            return NotFound(new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "Course of treatment not found",
                Detail = $"Treatment with ID {treatmentId} was not found."
            });
        }

        if (!await _accessService.CanManagePatientClinicalDataAsync(User, treatment.Condition.PatientId))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Status = StatusCodes.Status403Forbidden,
                Title = "Access denied",
                Detail = "Only an assigned doctor or administrator can update this course of treatment."
            });
        }

        treatment.Name = request.Name.Trim();
        treatment.Note = request.Note?.Trim();
        treatment.Status = request.Status;
        treatment.StartDate = request.StartDate!.Value;
        treatment.EndDate = request.EndDate;
        treatment.IsProofRequired = request.IsProofRequired;

        await _db.SaveChangesAsync();
        return Ok(MapToDto(treatment));
    }

    /// <summary>
    /// Deletes a Course of Treatment. Restricted to assigned Doctor.
    /// </summary>
    [HttpDelete("api/treatments/{treatmentId:int}")]
    [HttpDelete("api/conditions/{conditionId:int}/treatments/{treatmentId:int}")]
    [HttpDelete("api/patients/{patientId:int}/conditions/{conditionId:int}/treatments/{treatmentId:int}")]
    [Authorize(Roles = AppRoles.Doctor)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteTreatment(
        int treatmentId,
        [FromRoute] int? conditionId = null,
        [FromRoute] int? patientId = null)
    {
        var treatment = await _db.CoursesOfTreatment
            .Include(t => t.Condition)
            .FirstOrDefaultAsync(t => t.Id == treatmentId);

        if (treatment == null ||
            (conditionId.HasValue && treatment.ConditionId != conditionId.Value) ||
            (patientId.HasValue && treatment.Condition.PatientId != patientId.Value))
        {
            return NotFound(new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "Course of treatment not found",
                Detail = $"Treatment with ID {treatmentId} was not found."
            });
        }

        if (!await _accessService.CanManagePatientClinicalDataAsync(User, treatment.Condition.PatientId))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Status = StatusCodes.Status403Forbidden,
                Title = "Access denied",
                Detail = "Only an assigned doctor or administrator can delete this course of treatment."
            });
        }

        _db.CoursesOfTreatment.Remove(treatment);
        await _db.SaveChangesAsync();
        return NoContent();
    }

    private static TreatmentDto MapToDto(CourseOfTreatmentEntity t) => new()
    {
        Id = t.Id,
        ConditionId = t.ConditionId,
        ConditionName = t.Condition?.Name,
        PatientId = t.Condition?.PatientId ?? 0,
        Name = t.Name,
        Note = t.Note,
        Status = t.Status,
        StartDate = t.StartDate,
        EndDate = t.EndDate,
        IsProofRequired = t.IsProofRequired,
        ActionsCount = t.Actions?.Count ?? 0,
        Links = HypermediaService.ForTreatment(t.Id, t.ConditionId, t.Condition?.PatientId ?? 0)
    };
}
