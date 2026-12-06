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
public class ConditionsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly PatientAccessService _accessService;

    public ConditionsController(AppDbContext db, PatientAccessService accessService)
    {
        _db = db;
        _accessService = accessService;
    }

    /// <summary>
    /// Lists medical conditions with pagination, filtering (by status, patientId, search), and hypermedia.
    /// Supports both /api/conditions and hierarchical /api/patients/{patientId}/conditions.
    /// </summary>
    [HttpGet("api/conditions")]
    [HttpGet("api/patients/{patientId:int}/conditions")]
    [ProducesResponseType(typeof(PagedResponse<ConditionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PagedResponse<ConditionDto>>> GetConditions(
        [FromRoute] int? patientId = null,
        [FromQuery] int? filterPatientId = null,
        [FromQuery] string? status = null,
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

        var targetPatientId = patientId ?? filterPatientId;
        if (targetPatientId.HasValue)
        {
            var patientExists = await _db.Patients.AnyAsync(p => p.Id == targetPatientId.Value);
            if (!patientExists)
            {
                return NotFound(new ProblemDetails
                {
                    Status = StatusCodes.Status404NotFound,
                    Title = "Patient not found",
                    Detail = $"Patient with ID {targetPatientId.Value} was not found."
                });
            }

            if (!await _accessService.CanViewPatientClinicalDataAsync(User, targetPatientId.Value))
            {
                return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
                {
                    Status = StatusCodes.Status403Forbidden,
                    Title = "Access denied",
                    Detail = "You are not authorized to view conditions for this patient."
                });
            }
        }

        var clinicalPatientIds = await _accessService.GetClinicalPatientIdsAsync(User);

        var query = _db.Conditions
            .Include(c => c.Patient).ThenInclude(p => p.User)
            .Include(c => c.CoursesOfTreatment)
            .AsQueryable();

        if (targetPatientId.HasValue)
        {
            query = query.Where(c => c.PatientId == targetPatientId.Value);
        }
        else
        {
            query = query.Where(c => clinicalPatientIds.Contains(c.PatientId));
        }

        if (parsedStatus.HasValue)
        {
            query = query.Where(c => c.Status == parsedStatus.Value);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(c =>
                c.Name.ToLower().Contains(term) ||
                (c.Note != null && c.Note.ToLower().Contains(term)));
        }

        var totalCount = await query.CountAsync();
        var items = await query
            .OrderBy(c => c.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        var dtos = items.Select(MapToDto).ToList();
        var basePath = patientId.HasValue ? $"/api/patients/{patientId.Value}/conditions" : "/api/conditions";

        return Ok(HypermediaService.CreatePagedResponse(Response, dtos, page, pageSize, totalCount, basePath));
    }

    /// <summary>
    /// Gets a single Condition by ID (supports flat and patient-scoped URL).
    /// </summary>
    [HttpGet("api/conditions/{conditionId:int}")]
    [HttpGet("api/patients/{patientId:int}/conditions/{conditionId:int}")]
    [ProducesResponseType(typeof(ConditionDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ConditionDto>> GetCondition(int conditionId, [FromRoute] int? patientId = null)
    {
        var condition = await _db.Conditions
            .Include(c => c.Patient).ThenInclude(p => p.User)
            .Include(c => c.CoursesOfTreatment)
            .FirstOrDefaultAsync(c => c.Id == conditionId);

        if (condition == null || (patientId.HasValue && condition.PatientId != patientId.Value))
        {
            return NotFound(new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "Condition not found",
                Detail = patientId.HasValue
                    ? $"Condition {conditionId} was not found under Patient {patientId.Value}."
                    : $"Condition with ID {conditionId} was not found."
            });
        }

        if (!await _accessService.CanViewPatientClinicalDataAsync(User, condition.PatientId))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Status = StatusCodes.Status403Forbidden,
                Title = "Access denied",
                Detail = "You are not authorized to view this condition."
            });
        }

        return Ok(MapToDto(condition));
    }

    /// <summary>
    /// Creates a new Condition for a Patient. Restricted to assigned Doctor.
    /// </summary>
    [HttpPost("api/conditions")]
    [HttpPost("api/patients/{patientId:int}/conditions")]
    [Authorize(Roles = AppRoles.Doctor)]
    [ProducesResponseType(typeof(ConditionDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<ConditionDto>> CreateCondition(
        [FromBody] CreateConditionRequest request,
        [FromRoute] int? patientId = null)
    {
        var targetPatientId = patientId ?? request.PatientId;
        if (!targetPatientId.HasValue || targetPatientId.Value <= 0)
        {
            return UnprocessableEntity(new ProblemDetails
            {
                Status = StatusCodes.Status422UnprocessableEntity,
                Title = "Missing PatientId",
                Detail = "Provide a valid PatientId in the URL route or request body."
            });
        }

        var patient = await _db.Patients
            .Include(p => p.User)
            .FirstOrDefaultAsync(p => p.Id == targetPatientId.Value);

        if (patient == null)
        {
            return NotFound(new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "Patient not found",
                Detail = $"Patient with ID {targetPatientId.Value} does not exist."
            });
        }

        if (!await _accessService.CanManagePatientClinicalDataAsync(User, targetPatientId.Value))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Status = StatusCodes.Status403Forbidden,
                Title = "Access denied",
                Detail = "Only an assigned doctor or administrator can create medical conditions for this patient."
            });
        }

        var condition = new ConditionEntity
        {
            PatientId = targetPatientId.Value,
            Name = request.Name.Trim(),
            Note = request.Note?.Trim(),
            Status = request.Status
        };

        _db.Conditions.Add(condition);
        await _db.SaveChangesAsync();

        condition.Patient = patient;
        return CreatedAtAction(nameof(GetCondition), new { conditionId = condition.Id }, MapToDto(condition));
    }

    /// <summary>
    /// Updates an existing Condition. Restricted to assigned Doctor.
    /// </summary>
    [HttpPut("api/conditions/{conditionId:int}")]
    [HttpPut("api/patients/{patientId:int}/conditions/{conditionId:int}")]
    [Authorize(Roles = AppRoles.Doctor)]
    [ProducesResponseType(typeof(ConditionDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ConditionDto>> UpdateCondition(
        int conditionId,
        [FromBody] UpdateConditionRequest request,
        [FromRoute] int? patientId = null)
    {
        var condition = await _db.Conditions
            .Include(c => c.Patient).ThenInclude(p => p.User)
            .Include(c => c.CoursesOfTreatment)
            .FirstOrDefaultAsync(c => c.Id == conditionId);

        if (condition == null || (patientId.HasValue && condition.PatientId != patientId.Value))
        {
            return NotFound(new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "Condition not found",
                Detail = $"Condition with ID {conditionId} was not found."
            });
        }

        if (!await _accessService.CanManagePatientClinicalDataAsync(User, condition.PatientId))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Status = StatusCodes.Status403Forbidden,
                Title = "Access denied",
                Detail = "Only an assigned doctor or administrator can update this condition."
            });
        }

        condition.Name = request.Name.Trim();
        condition.Note = request.Note?.Trim();
        condition.Status = request.Status;

        await _db.SaveChangesAsync();
        return Ok(MapToDto(condition));
    }

    /// <summary>
    /// Deletes a Condition. Restricted to assigned Doctor.
    /// </summary>
    [HttpDelete("api/conditions/{conditionId:int}")]
    [HttpDelete("api/patients/{patientId:int}/conditions/{conditionId:int}")]
    [Authorize(Roles = AppRoles.Doctor)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteCondition(int conditionId, [FromRoute] int? patientId = null)
    {
        var condition = await _db.Conditions.FirstOrDefaultAsync(c => c.Id == conditionId);
        if (condition == null || (patientId.HasValue && condition.PatientId != patientId.Value))
        {
            return NotFound(new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "Condition not found",
                Detail = $"Condition with ID {conditionId} was not found."
            });
        }

        if (!await _accessService.CanManagePatientClinicalDataAsync(User, condition.PatientId))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Status = StatusCodes.Status403Forbidden,
                Title = "Access denied",
                Detail = "Only an assigned doctor or administrator can delete this condition."
            });
        }

        _db.Conditions.Remove(condition);
        await _db.SaveChangesAsync();
        return NoContent();
    }

    private static ConditionDto MapToDto(ConditionEntity c) => new()
    {
        Id = c.Id,
        PatientId = c.PatientId,
        PatientName = c.Patient?.User?.Name,
        Name = c.Name,
        Note = c.Note,
        Status = c.Status,
        TreatmentsCount = c.CoursesOfTreatment?.Count ?? 0,
        Links = HypermediaService.ForCondition(c.Id, c.PatientId)
    };
}
