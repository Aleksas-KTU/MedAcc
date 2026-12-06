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
public class ActionsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly PatientAccessService _accessService;

    public ActionsController(AppDbContext db, PatientAccessService accessService)
    {
        _db = db;
        _accessService = accessService;
    }

    /// <summary>
    /// Lists scheduled medication actions with pagination, filtering, and hypermedia.
    /// Supports 3-object hierarchical URL: GET /api/conditions/{conditionId}/treatments/{treatmentId}/actions
    /// as well as 4-object and flat URLs.
    /// </summary>
    [HttpGet("api/actions")]
    [HttpGet("api/treatments/{treatmentId:int}/actions")]
    [HttpGet("api/conditions/{conditionId:int}/treatments/{treatmentId:int}/actions")]
    [HttpGet("api/patients/{patientId:int}/conditions/{conditionId:int}/treatments/{treatmentId:int}/actions")]
    [ProducesResponseType(typeof(PagedResponse<ActionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PagedResponse<ActionDto>>> GetActions(
        [FromRoute] int? patientId = null,
        [FromRoute] int? conditionId = null,
        [FromRoute] int? treatmentId = null,
        [FromQuery] int? filterTreatmentId = null,
        [FromQuery] int? drugId = null,
        [FromQuery] bool? completed = null,
        [FromQuery] DateTime? fromDate = null,
        [FromQuery] DateTime? toDate = null,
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

        if (fromDate.HasValue && toDate.HasValue && fromDate.Value > toDate.Value)
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Invalid date range filter",
                Detail = "fromDate cannot be later than toDate."
            });
        }

        var targetTreatmentId = treatmentId ?? filterTreatmentId;
        if (targetTreatmentId.HasValue)
        {
            var treatment = await _db.CoursesOfTreatment
                .Include(t => t.Condition)
                .FirstOrDefaultAsync(t => t.Id == targetTreatmentId.Value);

            if (treatment == null ||
                (conditionId.HasValue && treatment.ConditionId != conditionId.Value) ||
                (patientId.HasValue && treatment.Condition.PatientId != patientId.Value))
            {
                return NotFound(new ProblemDetails
                {
                    Status = StatusCodes.Status404NotFound,
                    Title = "Hierarchy resource not found",
                    Detail = conditionId.HasValue
                        ? $"Treatment {targetTreatmentId.Value} was not found under Condition {conditionId.Value}."
                        : $"Treatment {targetTreatmentId.Value} was not found."
                });
            }

            if (!await _accessService.CanViewPatientAdherenceAsync(User, treatment.Condition.PatientId))
            {
                return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
                {
                    Status = StatusCodes.Status403Forbidden,
                    Title = "Access denied",
                    Detail = "You are not authorized to view medication actions for this patient."
                });
            }
        }

        var adherencePatientIds = await _accessService.GetAdherencePatientIdsAsync(User);

        var query = _db.Actions
            .Include(a => a.CourseOfTreatment).ThenInclude(t => t.Condition)
            .Include(a => a.Drug)
            .Include(a => a.Proof)
            .Include(a => a.Comments)
            .AsQueryable();

        if (targetTreatmentId.HasValue)
        {
            query = query.Where(a => a.CourseOfTreatmentId == targetTreatmentId.Value);
        }
        else
        {
            query = query.Where(a => adherencePatientIds.Contains(a.CourseOfTreatment.Condition.PatientId));
        }

        if (drugId.HasValue)
        {
            query = query.Where(a => a.DrugId == drugId.Value);
        }

        if (completed.HasValue)
        {
            query = query.Where(a => a.Completed == completed.Value);
        }

        if (fromDate.HasValue)
        {
            query = query.Where(a => a.Date >= fromDate.Value);
        }

        if (toDate.HasValue)
        {
            query = query.Where(a => a.Date <= toDate.Value);
        }

        var totalCount = await query.CountAsync();
        var items = await query
            .OrderBy(a => a.Date)
            .ThenBy(a => a.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        var dtos = items.Select(MapToDto).ToList();

        var basePath = patientId.HasValue && conditionId.HasValue && treatmentId.HasValue
            ? $"/api/patients/{patientId.Value}/conditions/{conditionId.Value}/treatments/{treatmentId.Value}/actions"
            : conditionId.HasValue && treatmentId.HasValue
                ? $"/api/conditions/{conditionId.Value}/treatments/{treatmentId.Value}/actions"
                : treatmentId.HasValue
                    ? $"/api/treatments/{treatmentId.Value}/actions"
                    : "/api/actions";

        return Ok(HypermediaService.CreatePagedResponse(Response, dtos, page, pageSize, totalCount, basePath));
    }

    /// <summary>
    /// Retrieves a single Medication Action by ID (supports flat and 3/4-level hierarchical URLs).
    /// </summary>
    [HttpGet("api/actions/{actionId:int}")]
    [HttpGet("api/treatments/{treatmentId:int}/actions/{actionId:int}")]
    [HttpGet("api/conditions/{conditionId:int}/treatments/{treatmentId:int}/actions/{actionId:int}")]
    [HttpGet("api/patients/{patientId:int}/conditions/{conditionId:int}/treatments/{treatmentId:int}/actions/{actionId:int}")]
    [ProducesResponseType(typeof(ActionDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ActionDto>> GetAction(
        int actionId,
        [FromRoute] int? treatmentId = null,
        [FromRoute] int? conditionId = null,
        [FromRoute] int? patientId = null)
    {
        var action = await _db.Actions
            .Include(a => a.CourseOfTreatment).ThenInclude(t => t.Condition)
            .Include(a => a.Drug)
            .Include(a => a.Proof)
            .Include(a => a.Comments)
            .FirstOrDefaultAsync(a => a.Id == actionId);

        if (action == null ||
            (treatmentId.HasValue && action.CourseOfTreatmentId != treatmentId.Value) ||
            (conditionId.HasValue && action.CourseOfTreatment.ConditionId != conditionId.Value) ||
            (patientId.HasValue && action.CourseOfTreatment.Condition.PatientId != patientId.Value))
        {
            return NotFound(new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "Action not found in hierarchy",
                Detail = conditionId.HasValue && treatmentId.HasValue
                    ? $"Action {actionId} was not found under Condition {conditionId.Value} -> Treatment {treatmentId.Value}."
                    : $"Action with ID {actionId} was not found."
            });
        }

        if (!await _accessService.CanViewPatientAdherenceAsync(User, action.CourseOfTreatment.Condition.PatientId))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Status = StatusCodes.Status403Forbidden,
                Title = "Access denied",
                Detail = "You are not authorized to view this medication action."
            });
        }

        return Ok(MapToDto(action));
    }

    /// <summary>
    /// Creates a new Medication Action and automatically schedules PreDose, DoseTime, FollowUp, and Buddy/Doctor Reminders.
    /// Restricted to assigned Doctor.
    /// </summary>
    [HttpPost("api/actions")]
    [HttpPost("api/treatments/{treatmentId:int}/actions")]
    [HttpPost("api/conditions/{conditionId:int}/treatments/{treatmentId:int}/actions")]
    [HttpPost("api/patients/{patientId:int}/conditions/{conditionId:int}/treatments/{treatmentId:int}/actions")]
    [Authorize(Roles = AppRoles.Doctor)]
    [ProducesResponseType(typeof(ActionDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<ActionDto>> CreateAction(
        [FromBody] CreateActionRequest request,
        [FromRoute] int? treatmentId = null,
        [FromRoute] int? conditionId = null,
        [FromRoute] int? patientId = null)
    {
        var targetTreatmentId = treatmentId ?? request.CourseOfTreatmentId;
        if (!targetTreatmentId.HasValue || targetTreatmentId.Value <= 0)
        {
            return UnprocessableEntity(new ProblemDetails
            {
                Status = StatusCodes.Status422UnprocessableEntity,
                Title = "Missing CourseOfTreatmentId",
                Detail = "Provide a valid CourseOfTreatmentId in the URL route or request body."
            });
        }

        var treatment = await _db.CoursesOfTreatment
            .Include(t => t.Condition)
                .ThenInclude(c => c.Patient)
                    .ThenInclude(p => p.PatientBuddies)
            .Include(t => t.Condition)
                .ThenInclude(c => c.Patient)
                    .ThenInclude(p => p.PatientDoctors)
            .FirstOrDefaultAsync(t => t.Id == targetTreatmentId.Value);

        if (treatment == null ||
            (conditionId.HasValue && treatment.ConditionId != conditionId.Value) ||
            (patientId.HasValue && treatment.Condition.PatientId != patientId.Value))
        {
            return NotFound(new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "Course of treatment not found in hierarchy",
                Detail = $"Treatment with ID {targetTreatmentId.Value} was not found."
            });
        }

        if (!await _accessService.CanManagePatientClinicalDataAsync(User, treatment.Condition.PatientId))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Status = StatusCodes.Status403Forbidden,
                Title = "Access denied",
                Detail = "Only an assigned doctor or administrator can schedule medication actions for this patient."
            });
        }

        DrugEntity? drug = null;
        if (request.DrugId.HasValue)
        {
            drug = await _db.Drugs.FirstOrDefaultAsync(d => d.Id == request.DrugId.Value);
            if (drug == null)
            {
                return NotFound(new ProblemDetails
                {
                    Status = StatusCodes.Status404NotFound,
                    Title = "Drug not found",
                    Detail = $"Drug with ID {request.DrugId.Value} does not exist."
                });
            }
        }

        if (request.Completed && treatment.IsProofRequired && string.IsNullOrWhiteSpace(request.FotoProof))
        {
            return UnprocessableEntity(new ProblemDetails
            {
                Status = StatusCodes.Status422UnprocessableEntity,
                Title = "Photo proof required",
                Detail = "This course of treatment requires photo proof (FotoProof) before marking an action as completed."
            });
        }

        var action = new ActionEntity
        {
            CourseOfTreatmentId = treatment.Id,
            DrugId = request.DrugId,
            Date = request.Date!.Value,
            Completed = request.Completed,
            Instruction = request.Instruction?.Trim()
        };

        _db.Actions.Add(action);
        await _db.SaveChangesAsync();

        if (!string.IsNullOrWhiteSpace(request.FotoProof))
        {
            var proof = new ProofEntity
            {
                ActionId = action.Id,
                FotoProof = request.FotoProof.Trim()
            };
            _db.Proofs.Add(proof);
            action.Proof = proof;
        }

        // Automatically generate Reminder workflow entries (PreDose, DoseTime, PatientFollowUp, BuddyAlert)
        var patientUserId = treatment.Condition.Patient.UserId;
        var doseTime = action.Date;
        var remindersToCreate = new List<ReminderEntity>
        {
            new()
            {
                ActionId = action.Id,
                RecipientUserId = patientUserId,
                TargetTime = doseTime.AddMinutes(-30),
                Type = ReminderTypeEnum.PreDose,
                IsSent = false,
                IsCancelled = action.Completed
            },
            new()
            {
                ActionId = action.Id,
                RecipientUserId = patientUserId,
                TargetTime = doseTime,
                Type = ReminderTypeEnum.DoseTime,
                IsSent = false,
                IsCancelled = action.Completed
            },
            new()
            {
                ActionId = action.Id,
                RecipientUserId = patientUserId,
                TargetTime = doseTime.AddMinutes(15),
                Type = ReminderTypeEnum.PatientFollowUp,
                IsSent = false,
                IsCancelled = action.Completed
            }
        };

        foreach (var buddyLink in treatment.Condition.Patient.PatientBuddies)
        {
            remindersToCreate.Add(new ReminderEntity
            {
                ActionId = action.Id,
                RecipientUserId = buddyLink.BuddyId,
                TargetTime = doseTime.AddMinutes(30),
                Type = ReminderTypeEnum.BuddyAlert,
                IsSent = false,
                IsCancelled = action.Completed
            });
        }

        _db.Reminders.AddRange(remindersToCreate);
        await _db.SaveChangesAsync();

        action.CourseOfTreatment = treatment;
        action.Drug = drug;

        return CreatedAtAction(nameof(GetAction), new { actionId = action.Id }, MapToDto(action));
    }

    /// <summary>
    /// Updates a Medication Action (e.g. Patient marking dose Completed + attaching FotoProof, or Doctor updating schedule).
    /// Enforces Is_Proof_Required and automatically cancels escalation reminders when completed.
    /// </summary>
    [HttpPut("api/actions/{actionId:int}")]
    [HttpPut("api/treatments/{treatmentId:int}/actions/{actionId:int}")]
    [HttpPut("api/conditions/{conditionId:int}/treatments/{treatmentId:int}/actions/{actionId:int}")]
    [HttpPut("api/patients/{patientId:int}/conditions/{conditionId:int}/treatments/{treatmentId:int}/actions/{actionId:int}")]
    [ProducesResponseType(typeof(ActionDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<ActionDto>> UpdateAction(
        int actionId,
        [FromBody] UpdateActionRequest request,
        [FromRoute] int? treatmentId = null,
        [FromRoute] int? conditionId = null,
        [FromRoute] int? patientId = null)
    {
        var action = await _db.Actions
            .Include(a => a.CourseOfTreatment).ThenInclude(t => t.Condition)
            .Include(a => a.Drug)
            .Include(a => a.Proof)
            .Include(a => a.Comments)
            .Include(a => a.Reminders)
            .FirstOrDefaultAsync(a => a.Id == actionId);

        if (action == null ||
            (treatmentId.HasValue && action.CourseOfTreatmentId != treatmentId.Value) ||
            (conditionId.HasValue && action.CourseOfTreatment.ConditionId != conditionId.Value) ||
            (patientId.HasValue && action.CourseOfTreatment.Condition.PatientId != patientId.Value))
        {
            return NotFound(new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "Action not found",
                Detail = $"Action with ID {actionId} was not found."
            });
        }

        var ownerPatientId = action.CourseOfTreatment.Condition.PatientId;
        if (!await _accessService.CanCompleteOrProofActionAsync(User, ownerPatientId))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Status = StatusCodes.Status403Forbidden,
                Title = "Access denied",
                Detail = "Only the patient or their assigned doctor can update or complete this action."
            });
        }

        // Prescription Integrity: only an assigned Doctor may alter prescribed drug, schedule, or instructions
        bool isAssignedDoctor = await _accessService.CanManagePatientClinicalDataAsync(User, ownerPatientId);
        if (!isAssignedDoctor)
        {
            bool drugChanged = request.DrugId.HasValue && request.DrugId != action.DrugId;
            bool dateChanged = request.Date.HasValue && request.Date.Value != action.Date;
            bool instructionChanged = !string.Equals(request.Instruction?.Trim(), action.Instruction?.Trim(), StringComparison.Ordinal);

            if (drugChanged || dateChanged || instructionChanged)
            {
                return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
                {
                    Status = StatusCodes.Status403Forbidden,
                    Title = "Prescription integrity violation",
                    Detail = "Patients cannot alter the prescribed drug, scheduled date/time, or clinical instructions. You may only update completion status and photo proof."
                });
            }
        }

        if (request.DrugId.HasValue && request.DrugId != action.DrugId)
        {
            var drug = await _db.Drugs.FirstOrDefaultAsync(d => d.Id == request.DrugId.Value);
            if (drug == null)
            {
                return NotFound(new ProblemDetails
                {
                    Status = StatusCodes.Status404NotFound,
                    Title = "Drug not found",
                    Detail = $"Drug with ID {request.DrugId.Value} does not exist."
                });
            }
            action.Drug = drug;
            action.DrugId = drug.Id;
        }

        if (!string.IsNullOrWhiteSpace(request.FotoProof))
        {
            if (action.Proof == null)
            {
                var newProof = new ProofEntity
                {
                    ActionId = action.Id,
                    FotoProof = request.FotoProof.Trim()
                };
                _db.Proofs.Add(newProof);
                action.Proof = newProof;
            }
            else
            {
                action.Proof.FotoProof = request.FotoProof.Trim();
            }
        }

        bool hasProofNow = action.Proof != null || !string.IsNullOrWhiteSpace(request.FotoProof);
        if (request.Completed && action.CourseOfTreatment.IsProofRequired && !hasProofNow)
        {
            return UnprocessableEntity(new ProblemDetails
            {
                Status = StatusCodes.Status422UnprocessableEntity,
                Title = "Photo proof required",
                Detail = "This course of treatment has Is_Proof_Required = true. Upload a proof photo (or provide FotoProof) before marking the action as completed."
            });
        }

        action.Date = request.Date!.Value;
        action.Completed = request.Completed;
        action.Instruction = request.Instruction?.Trim();

        // Soft-cancel pending reminders when action is marked completed
        if (action.Completed)
        {
            foreach (var r in action.Reminders.Where(r => !r.IsSent && !r.IsCancelled))
            {
                r.IsCancelled = true;
            }
        }

        await _db.SaveChangesAsync();
        return Ok(MapToDto(action));
    }

    /// <summary>
    /// Deletes a Medication Action. Restricted to assigned Doctor.
    /// </summary>
    [HttpDelete("api/actions/{actionId:int}")]
    [HttpDelete("api/treatments/{treatmentId:int}/actions/{actionId:int}")]
    [HttpDelete("api/conditions/{conditionId:int}/treatments/{treatmentId:int}/actions/{actionId:int}")]
    [HttpDelete("api/patients/{patientId:int}/conditions/{conditionId:int}/treatments/{treatmentId:int}/actions/{actionId:int}")]
    [Authorize(Roles = AppRoles.Doctor)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteAction(
        int actionId,
        [FromRoute] int? treatmentId = null,
        [FromRoute] int? conditionId = null,
        [FromRoute] int? patientId = null)
    {
        var action = await _db.Actions
            .Include(a => a.CourseOfTreatment).ThenInclude(t => t.Condition)
            .FirstOrDefaultAsync(a => a.Id == actionId);

        if (action == null ||
            (treatmentId.HasValue && action.CourseOfTreatmentId != treatmentId.Value) ||
            (conditionId.HasValue && action.CourseOfTreatment.ConditionId != conditionId.Value) ||
            (patientId.HasValue && action.CourseOfTreatment.Condition.PatientId != patientId.Value))
        {
            return NotFound(new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "Action not found",
                Detail = $"Action with ID {actionId} was not found."
            });
        }

        if (!await _accessService.CanManagePatientClinicalDataAsync(User, action.CourseOfTreatment.Condition.PatientId))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Status = StatusCodes.Status403Forbidden,
                Title = "Access denied",
                Detail = "Only an assigned doctor or administrator can delete a scheduled medication action."
            });
        }

        _db.Actions.Remove(action);
        await _db.SaveChangesAsync();
        return NoContent();
    }

    private static ActionDto MapToDto(ActionEntity a) => new()
    {
        Id = a.Id,
        CourseOfTreatmentId = a.CourseOfTreatmentId,
        CourseOfTreatmentName = a.CourseOfTreatment?.Name,
        ConditionId = a.CourseOfTreatment?.ConditionId ?? 0,
        PatientId = a.CourseOfTreatment?.Condition?.PatientId ?? 0,
        DrugId = a.DrugId,
        DrugName = a.Drug?.Name,
        Date = a.Date,
        Completed = a.Completed,
        Instruction = a.Instruction,
        IsProofRequired = a.CourseOfTreatment?.IsProofRequired ?? false,
        FotoProof = a.Proof?.FotoProof,
        CommentsCount = a.Comments?.Count ?? 0,
        Links = HypermediaService.ForAction(
            a.Id,
            a.CourseOfTreatmentId,
            a.CourseOfTreatment?.ConditionId ?? 0,
            a.CourseOfTreatment?.Condition?.PatientId ?? 0,
            a.Proof != null)
    };
}
