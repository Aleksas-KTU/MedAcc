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
public class RemindersController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly PatientAccessService _accessService;

    public RemindersController(AppDbContext db, PatientAccessService accessService)
    {
        _db = db;
        _accessService = accessService;
    }

    /// <summary>
    /// Lists medication reminders with pagination, filtering (type, isSent, isCancelled, recipientUserId), and hypermedia.
    /// Supports /api/reminders and /api/actions/{actionId}/reminders.
    /// </summary>
    [HttpGet("api/reminders")]
    [HttpGet("api/actions/{actionId:int}/reminders")]
    [ProducesResponseType(typeof(PagedResponse<ReminderDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PagedResponse<ReminderDto>>> GetReminders(
        [FromRoute] int? actionId = null,
        [FromQuery] string? type = null,
        [FromQuery] bool? isSent = null,
        [FromQuery] bool? isCancelled = null,
        [FromQuery] int? recipientUserId = null,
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

        ReminderTypeEnum? parsedType = null;
        if (!string.IsNullOrWhiteSpace(type))
        {
            if (!Enum.TryParse<ReminderTypeEnum>(type, true, out var rt))
            {
                return BadRequest(new ProblemDetails
                {
                    Status = StatusCodes.Status400BadRequest,
                    Title = "Invalid reminder type filter",
                    Detail = "Type must be one of: PreDose, DoseTime, PatientFollowUp, BuddyAlert, DoctorAlert."
                });
            }
            parsedType = rt;
        }

        bool hasClinicalAccessForAction = false;
        if (actionId.HasValue)
        {
            var action = await _db.Actions
                .Include(a => a.CourseOfTreatment).ThenInclude(t => t.Condition)
                .FirstOrDefaultAsync(a => a.Id == actionId.Value);

            if (action == null)
            {
                return NotFound(new ProblemDetails
                {
                    Status = StatusCodes.Status404NotFound,
                    Title = "Action not found",
                    Detail = $"Action with ID {actionId.Value} was not found."
                });
            }

            var patientId = action.CourseOfTreatment.Condition.PatientId;
            if (!await _accessService.CanViewPatientAdherenceAsync(User, patientId))
            {
                return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
                {
                    Status = StatusCodes.Status403Forbidden,
                    Title = "Access denied",
                    Detail = "You are not authorized to view reminders for this action."
                });
            }

            hasClinicalAccessForAction = await _accessService.CanViewPatientClinicalDataAsync(User, patientId);
        }

        var adherencePatientIds = await _accessService.GetAdherencePatientIdsAsync(User);
        var clinicalPatientIds = await _accessService.GetClinicalPatientIdsAsync(User);
        var currentUserId = PatientAccessService.GetUserId(User);

        var query = _db.Reminders
            .Include(r => r.RecipientUser)
            .Include(r => r.Action).ThenInclude(a => a.CourseOfTreatment).ThenInclude(t => t.Condition)
            .AsQueryable();

        if (actionId.HasValue)
        {
            query = query.Where(r => r.ActionId == actionId.Value);
            if (!hasClinicalAccessForAction)
            {
                query = query.Where(r => currentUserId.HasValue && r.RecipientUserId == currentUserId.Value);
            }
        }
        else
        {
            query = query.Where(r =>
                clinicalPatientIds.Contains(r.Action.CourseOfTreatment.Condition.PatientId) ||
                (adherencePatientIds.Contains(r.Action.CourseOfTreatment.Condition.PatientId) &&
                 currentUserId.HasValue && r.RecipientUserId == currentUserId.Value));
        }

        if (parsedType.HasValue)
        {
            query = query.Where(r => r.Type == parsedType.Value);
        }

        if (isSent.HasValue)
        {
            query = query.Where(r => r.IsSent == isSent.Value);
        }

        if (isCancelled.HasValue)
        {
            query = query.Where(r => r.IsCancelled == isCancelled.Value);
        }

        if (recipientUserId.HasValue)
        {
            query = query.Where(r => r.RecipientUserId == recipientUserId.Value);
        }

        var totalCount = await query.CountAsync();
        var items = await query
            .OrderBy(r => r.TargetTime)
            .ThenBy(r => r.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        var dtos = items.Select(MapToDto).ToList();
        var basePath = actionId.HasValue ? $"/api/actions/{actionId.Value}/reminders" : "/api/reminders";

        return Ok(HypermediaService.CreatePagedResponse(Response, dtos, page, pageSize, totalCount, basePath));
    }

    /// <summary>
    /// Gets a specific Reminder by ID.
    /// </summary>
    [HttpGet("api/reminders/{reminderId:int}")]
    [ProducesResponseType(typeof(ReminderDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ReminderDto>> GetReminder(int reminderId)
    {
        var reminder = await _db.Reminders
            .Include(r => r.RecipientUser)
            .Include(r => r.Action).ThenInclude(a => a.CourseOfTreatment).ThenInclude(t => t.Condition)
            .FirstOrDefaultAsync(r => r.Id == reminderId);

        if (reminder == null)
        {
            return NotFound(new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "Reminder not found",
                Detail = $"Reminder with ID {reminderId} was not found."
            });
        }

        var currentUserId = PatientAccessService.GetUserId(User);
        var patientId = reminder.Action.CourseOfTreatment.Condition.PatientId;
        bool hasClinicalAccess = await _accessService.CanViewPatientClinicalDataAsync(User, patientId);
        bool isRecipientWithAdherenceAccess = currentUserId.HasValue &&
                                              reminder.RecipientUserId == currentUserId.Value &&
                                              await _accessService.CanViewPatientAdherenceAsync(User, patientId);

        if (!hasClinicalAccess && !isRecipientWithAdherenceAccess)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Status = StatusCodes.Status403Forbidden,
                Title = "Access denied",
                Detail = "You are not authorized to view this reminder."
            });
        }

        return Ok(MapToDto(reminder));
    }

    /// <summary>
    /// Creates a new Reminder for a Medication Action. Restricted to assigned Doctor.
    /// </summary>
    [HttpPost("api/reminders")]
    [HttpPost("api/actions/{actionId:int}/reminders")]
    [Authorize(Roles = AppRoles.Doctor)]
    [ProducesResponseType(typeof(ReminderDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<ReminderDto>> CreateReminder(
        [FromBody] CreateReminderRequest request,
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

        if (!await _accessService.CanManagePatientClinicalDataAsync(User, action.CourseOfTreatment.Condition.PatientId))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Status = StatusCodes.Status403Forbidden,
                Title = "Access denied",
                Detail = "Only an assigned doctor or administrator can schedule reminders for this patient."
            });
        }

        var recipient = await _db.Users.FirstOrDefaultAsync(u => u.Id == request.RecipientUserId!.Value);
        if (recipient == null)
        {
            return NotFound(new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "Recipient user not found",
                Detail = $"User with ID {request.RecipientUserId!.Value} does not exist."
            });
        }

        var reminder = new ReminderEntity
        {
            ActionId = action.Id,
            RecipientUserId = recipient.Id,
            TargetTime = request.TargetTime!.Value,
            Type = request.Type,
            IsSent = false,
            IsCancelled = false
        };

        _db.Reminders.Add(reminder);
        await _db.SaveChangesAsync();

        reminder.RecipientUser = recipient;
        return CreatedAtAction(nameof(GetReminder), new { reminderId = reminder.Id }, MapToDto(reminder));
    }

    /// <summary>
    /// Updates a Reminder (e.g., TargetTime, IsCancelled, IsSent). Restricted to assigned Doctor.
    /// </summary>
    [HttpPut("api/reminders/{reminderId:int}")]
    [Authorize(Roles = AppRoles.Doctor)]
    [ProducesResponseType(typeof(ReminderDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ReminderDto>> UpdateReminder(int reminderId, [FromBody] UpdateReminderRequest request)
    {
        var reminder = await _db.Reminders
            .Include(r => r.RecipientUser)
            .Include(r => r.Action).ThenInclude(a => a.CourseOfTreatment).ThenInclude(t => t.Condition)
            .FirstOrDefaultAsync(r => r.Id == reminderId);

        if (reminder == null)
        {
            return NotFound(new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "Reminder not found",
                Detail = $"Reminder with ID {reminderId} was not found."
            });
        }

        if (!await _accessService.CanManagePatientClinicalDataAsync(User, reminder.Action.CourseOfTreatment.Condition.PatientId))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Status = StatusCodes.Status403Forbidden,
                Title = "Access denied",
                Detail = "Only an assigned doctor or administrator can update this reminder."
            });
        }

        reminder.TargetTime = request.TargetTime!.Value;
        reminder.Type = request.Type;
        reminder.IsSent = request.IsSent;
        reminder.IsCancelled = request.IsCancelled;
        reminder.SentAt = request.SentAt;

        await _db.SaveChangesAsync();
        return Ok(MapToDto(reminder));
    }

    /// <summary>
    /// Deletes a Reminder. Restricted to assigned Doctor.
    /// </summary>
    [HttpDelete("api/reminders/{reminderId:int}")]
    [Authorize(Roles = AppRoles.Doctor)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteReminder(int reminderId)
    {
        var reminder = await _db.Reminders
            .Include(r => r.Action).ThenInclude(a => a.CourseOfTreatment).ThenInclude(t => t.Condition)
            .FirstOrDefaultAsync(r => r.Id == reminderId);

        if (reminder == null)
        {
            return NotFound(new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "Reminder not found",
                Detail = $"Reminder with ID {reminderId} was not found."
            });
        }

        if (!await _accessService.CanManagePatientClinicalDataAsync(User, reminder.Action.CourseOfTreatment.Condition.PatientId))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Status = StatusCodes.Status403Forbidden,
                Title = "Access denied",
                Detail = "Only an assigned doctor or administrator can delete this reminder."
            });
        }

        _db.Reminders.Remove(reminder);
        await _db.SaveChangesAsync();
        return NoContent();
    }

    private static ReminderDto MapToDto(ReminderEntity r) => new()
    {
        Id = r.Id,
        ActionId = r.ActionId,
        RecipientUserId = r.RecipientUserId,
        RecipientName = r.RecipientUser?.Name,
        TargetTime = r.TargetTime,
        Type = r.Type,
        IsSent = r.IsSent,
        IsCancelled = r.IsCancelled,
        SentAt = r.SentAt,
        Links = HypermediaService.ForReminder(r.Id, r.ActionId)
    };
}
