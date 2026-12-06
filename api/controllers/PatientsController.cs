using Api.DTOs;
using Api.Models;
using Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Api.Controllers;

[ApiController]
[Route("api/patients")]
[Authorize]
[Produces("application/json")]
public class PatientsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly PatientAccessService _accessService;

    public PatientsController(AppDbContext db, PatientAccessService accessService)
    {
        _db = db;
        _accessService = accessService;
    }

    /// <summary>
    /// Lists patients accessible to the authenticated user with pagination, filtering, and hypermedia.
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(PagedResponse<PatientDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedResponse<PatientDto>>> GetPatients(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] string? sex = null,
        [FromQuery] int? minAge = null,
        [FromQuery] int? maxAge = null,
        [FromQuery] string? search = null)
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

        if (minAge.HasValue && maxAge.HasValue && minAge.Value > maxAge.Value)
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Invalid age filter range",
                Detail = "minAge cannot be greater than maxAge."
            });
        }

        var accessibleIds = await _accessService.GetAccessiblePatientIdsAsync(User);

        var query = _db.Patients
            .Include(p => p.User)
            .Include(p => p.PatientDoctors).ThenInclude(pd => pd.Doctor)
            .Include(p => p.PatientBuddies).ThenInclude(pb => pb.Buddy)
            .AsQueryable();

        if (accessibleIds != null)
        {
            query = query.Where(p => accessibleIds.Contains(p.Id));
        }

        if (!string.IsNullOrWhiteSpace(sex))
        {
            var normalizedSex = sex.Trim().ToLower();
            query = query.Where(p => p.Sex != null && p.Sex.ToLower() == normalizedSex);
        }

        if (minAge.HasValue)
        {
            query = query.Where(p => p.Age.HasValue && p.Age.Value >= minAge.Value);
        }

        if (maxAge.HasValue)
        {
            query = query.Where(p => p.Age.HasValue && p.Age.Value <= maxAge.Value);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(p =>
                p.User.Name.ToLower().Contains(term) ||
                p.User.UserName.ToLower().Contains(term) ||
                (p.Notes != null && p.Notes.ToLower().Contains(term)));
        }

        var totalCount = await query.CountAsync();
        var items = await query
            .OrderBy(p => p.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        var dtos = new List<PatientDto>(items.Count);
        foreach (var p in items)
        {
            bool includeClinicalPhi = await _accessService.CanViewPatientClinicalDataAsync(User, p.Id);
            dtos.Add(MapToDto(p, includeClinicalPhi));
        }

        return Ok(HypermediaService.CreatePagedResponse(Response, dtos, page, pageSize, totalCount, "/api/patients"));
    }

    /// <summary>
    /// Retrieves a specific patient profile by ID.
    /// </summary>
    [HttpGet("{patientId:int}")]
    [ProducesResponseType(typeof(PatientDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PatientDto>> GetPatient(int patientId)
    {
        var patient = await _db.Patients
            .Include(p => p.User)
            .Include(p => p.PatientDoctors).ThenInclude(pd => pd.Doctor)
            .Include(p => p.PatientBuddies).ThenInclude(pb => pb.Buddy)
            .FirstOrDefaultAsync(p => p.Id == patientId);

        if (patient == null)
        {
            return NotFound(new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "Patient not found",
                Detail = $"Patient with ID {patientId} was not found."
            });
        }

        if (!await _accessService.CanViewPatientAdministrativeAsync(User, patientId))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Status = StatusCodes.Status403Forbidden,
                Title = "Access denied",
                Detail = "You are not authorized to view this patient's medical profile."
            });
        }

        bool includeClinicalPhi = await _accessService.CanViewPatientClinicalDataAsync(User, patientId);
        return Ok(MapToDto(patient, includeClinicalPhi));
    }

    /// <summary>
    /// Composite Dashboard Endpoint (Lab 1 Multi-Entity Requirement):
    /// Aggregates Patient profile, Doctors, Buddies, Conditions, Courses of Treatment,
    /// Medication Actions, Adherence Metrics, Proofs, and Pending Reminders into a single dashboard resource.
    /// </summary>
    [HttpGet("{patientId:int}/dashboard")]
    [ProducesResponseType(typeof(PatientDashboardDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PatientDashboardDto>> GetPatientDashboard(int patientId)
    {
        var patient = await _db.Patients
            .Include(p => p.User)
            .Include(p => p.PatientDoctors).ThenInclude(pd => pd.Doctor)
            .Include(p => p.PatientBuddies).ThenInclude(pb => pb.Buddy)
            .Include(p => p.Conditions)
                .ThenInclude(c => c.CoursesOfTreatment)
                    .ThenInclude(t => t.Actions)
                        .ThenInclude(a => a.Drug)
            .Include(p => p.Conditions)
                .ThenInclude(c => c.CoursesOfTreatment)
                    .ThenInclude(t => t.Actions)
                        .ThenInclude(a => a.Proof)
            .Include(p => p.Conditions)
                .ThenInclude(c => c.CoursesOfTreatment)
                    .ThenInclude(t => t.Actions)
                        .ThenInclude(a => a.Comments)
            .FirstOrDefaultAsync(p => p.Id == patientId);

        if (patient == null)
        {
            return NotFound(new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "Patient not found",
                Detail = $"Patient with ID {patientId} was not found."
            });
        }

        if (!await _accessService.CanViewPatientAdherenceAsync(User, patientId))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Status = StatusCodes.Status403Forbidden,
                Title = "Access denied",
                Detail = "You are not authorized to view this patient's dashboard."
            });
        }

        bool includeClinicalPhi = await _accessService.CanViewPatientClinicalDataAsync(User, patientId);
        var currentUserId = PatientAccessService.GetUserId(User);

        var allConditions = patient.Conditions.ToList();
        var allTreatments = allConditions.SelectMany(c => c.CoursesOfTreatment).ToList();
        var allActions = allTreatments.SelectMany(t => t.Actions).OrderByDescending(a => a.Date).ToList();
        var actionIds = allActions.Select(a => a.Id).ToList();

        var remindersQuery = _db.Reminders
            .Include(r => r.RecipientUser)
            .Where(r => actionIds.Contains(r.ActionId) && !r.IsCancelled);

        if (!includeClinicalPhi && currentUserId.HasValue)
        {
            remindersQuery = remindersQuery.Where(r => r.RecipientUserId == currentUserId.Value);
        }

        var reminders = await remindersQuery
            .OrderBy(r => r.TargetTime)
            .ToListAsync();

        var now = DateTime.UtcNow;
        int totalActions = allActions.Count;
        int completedActions = allActions.Count(a => a.Completed);
        int overdueMissedActions = allActions.Count(a => !a.Completed && a.Date < now);
        int upcomingActions = allActions.Count(a => !a.Completed && a.Date >= now);
        int proofsCount = allActions.Count(a => a.Proof != null);
        double adherenceRate = totalActions == 0 ? 100.0 : Math.Round(completedActions * 100.0 / totalActions, 2);

        var dashboard = new PatientDashboardDto
        {
            Patient = MapToDto(patient, includeClinicalPhi),
            ActiveConditionsCount = includeClinicalPhi ? allConditions.Count(c => c.Status == StatusEnum.Active) : 0,
            ResolvedConditionsCount = includeClinicalPhi ? allConditions.Count(c => c.Status == StatusEnum.Resolved) : 0,
            ActiveTreatmentsCount = includeClinicalPhi ? allTreatments.Count(t => t.Status == StatusEnum.Active) : 0,
            AdherenceMetrics = new AdherenceMetricsDto
            {
                TotalScheduledActions = totalActions,
                CompletedActions = completedActions,
                OverdueMissedActions = overdueMissedActions,
                UpcomingActions = upcomingActions,
                AdherenceRatePercent = adherenceRate,
                ProofsUploadedCount = proofsCount,
                ActiveRemindersCount = reminders.Count(r => !r.IsSent && !r.IsCancelled)
            },
            ActiveConditions = includeClinicalPhi
                ? allConditions
                    .Where(c => c.Status == StatusEnum.Active)
                    .Select(c => new ConditionDto
                    {
                        Id = c.Id,
                        PatientId = c.PatientId,
                        PatientName = patient.User.Name,
                        Name = c.Name,
                        Note = c.Note,
                        Status = c.Status,
                        TreatmentsCount = c.CoursesOfTreatment.Count,
                        Links = HypermediaService.ForCondition(c.Id, c.PatientId)
                    }).ToList()
                : new List<ConditionDto>(),
            ActiveTreatments = includeClinicalPhi
                ? allTreatments
                    .Where(t => t.Status == StatusEnum.Active)
                    .Select(t => new TreatmentDto
                    {
                        Id = t.Id,
                        ConditionId = t.ConditionId,
                        ConditionName = t.Condition.Name,
                        PatientId = patient.Id,
                        Name = t.Name,
                        Note = t.Note,
                        Status = t.Status,
                        StartDate = t.StartDate,
                        EndDate = t.EndDate,
                        IsProofRequired = t.IsProofRequired,
                        ActionsCount = t.Actions.Count,
                        Links = HypermediaService.ForTreatment(t.Id, t.ConditionId, patient.Id)
                    }).ToList()
                : new List<TreatmentDto>(),
            RecentAndUpcomingActions = allActions
                .Take(10)
                .Select(a => new ActionDto
                {
                    Id = a.Id,
                    CourseOfTreatmentId = a.CourseOfTreatmentId,
                    CourseOfTreatmentName = a.CourseOfTreatment.Name,
                    ConditionId = a.CourseOfTreatment.ConditionId,
                    PatientId = patient.Id,
                    DrugId = a.DrugId,
                    DrugName = a.Drug?.Name,
                    Date = a.Date,
                    Completed = a.Completed,
                    Instruction = a.Instruction,
                    IsProofRequired = a.CourseOfTreatment.IsProofRequired,
                    FotoProof = a.Proof?.FotoProof,
                    CommentsCount = a.Comments.Count,
                    Links = HypermediaService.ForAction(a.Id, a.CourseOfTreatmentId, a.CourseOfTreatment.ConditionId, patient.Id, a.Proof != null)
                }).ToList(),
            PendingReminders = reminders
                .Where(r => !r.IsSent)
                .Select(r => new ReminderDto
                {
                    Id = r.Id,
                    ActionId = r.ActionId,
                    RecipientUserId = r.RecipientUserId,
                    RecipientName = r.RecipientUser.Name,
                    TargetTime = r.TargetTime,
                    Type = r.Type,
                    IsSent = r.IsSent,
                    IsCancelled = r.IsCancelled,
                    SentAt = r.SentAt,
                    Links = HypermediaService.ForReminder(r.Id, r.ActionId)
                }).ToList(),
            Links =
            [
                new($"/api/patients/{patientId}/dashboard", "self", "GET"),
                new($"/api/patients/{patientId}", "patient", "GET"),
                new($"/api/patients/{patientId}/conditions", "conditions", "GET")
            ]
        };

        return Ok(dashboard);
    }

    /// <summary>
    /// Creates a new Patient profile for an existing User. Restricted to Admin.
    /// </summary>
    [HttpPost]
    [Authorize(Roles = AppRoles.Admin)]
    [ProducesResponseType(typeof(PatientDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<PatientDto>> CreatePatient([FromBody] CreatePatientRequest request)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == request.UserId);
        if (user == null)
        {
            return NotFound(new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "User not found",
                Detail = $"User with ID {request.UserId} does not exist."
            });
        }

        var existingPatient = await _db.Patients.AnyAsync(p => p.UserId == request.UserId);
        if (existingPatient)
        {
            return Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "Patient profile already exists",
                Detail = $"User with ID {request.UserId} already has a Patient record."
            });
        }

        var patient = new PatientEntity
        {
            UserId = request.UserId,
            Notes = request.Notes,
            Age = request.Age,
            Weight = request.Weight,
            Sex = request.Sex,
            Height = request.Height
        };

        _db.Patients.Add(patient);
        await _db.SaveChangesAsync();

        var created = await _db.Patients
            .Include(p => p.User)
            .Include(p => p.PatientDoctors).ThenInclude(pd => pd.Doctor)
            .Include(p => p.PatientBuddies).ThenInclude(pb => pb.Buddy)
            .FirstAsync(p => p.Id == patient.Id);

        // Admin does not see clinical PHI fields in administrative responses
        return CreatedAtAction(nameof(GetPatient), new { patientId = created.Id }, MapToDto(created, includeClinicalPhi: false));
    }

    /// <summary>
    /// Updates an existing Patient profile. Allowed for the Patient themselves or an assigned Doctor.
    /// </summary>
    [HttpPut("{patientId:int}")]
    [ProducesResponseType(typeof(PatientDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PatientDto>> UpdatePatient(int patientId, [FromBody] UpdatePatientRequest request)
    {
        var patient = await _db.Patients
            .Include(p => p.User)
            .Include(p => p.PatientDoctors).ThenInclude(pd => pd.Doctor)
            .Include(p => p.PatientBuddies).ThenInclude(pb => pb.Buddy)
            .FirstOrDefaultAsync(p => p.Id == patientId);

        if (patient == null)
        {
            return NotFound(new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "Patient not found",
                Detail = $"Patient with ID {patientId} was not found."
            });
        }

        if (!await _accessService.CanCompleteOrProofActionAsync(User, patientId))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Status = StatusCodes.Status403Forbidden,
                Title = "Access denied",
                Detail = "Only the patient or their assigned doctor can update this patient profile."
            });
        }

        patient.Notes = request.Notes;
        patient.Age = request.Age;
        patient.Weight = request.Weight;
        patient.Sex = request.Sex;
        patient.Height = request.Height;

        await _db.SaveChangesAsync();
        return Ok(MapToDto(patient, includeClinicalPhi: true));
    }

    /// <summary>
    /// Deletes a Patient profile. Restricted to Admin.
    /// </summary>
    [HttpDelete("{patientId:int}")]
    [Authorize(Roles = AppRoles.Admin)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeletePatient(int patientId)
    {
        var patient = await _db.Patients.FirstOrDefaultAsync(p => p.Id == patientId);
        if (patient == null)
        {
            return NotFound(new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "Patient not found",
                Detail = $"Patient with ID {patientId} was not found."
            });
        }

        _db.Patients.Remove(patient);
        await _db.SaveChangesAsync();
        return NoContent();
    }

    /// <summary>
    /// Assigns a Doctor to a Patient (Patient_Doctors junction table). Restricted strictly to Admin.
    /// Target user must already hold the Doctor role.
    /// </summary>
    [HttpPost("{patientId:int}/doctors/{doctorUserId:int}")]
    [Authorize(Roles = AppRoles.Admin)]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> AssignDoctor(int patientId, int doctorUserId)
    {
        var patientExists = await _db.Patients.AnyAsync(p => p.Id == patientId);
        if (!patientExists)
            return NotFound(new ProblemDetails { Status = 404, Title = "Patient not found", Detail = $"Patient {patientId} does not exist." });

        var doctorUser = await _db.Users.FirstOrDefaultAsync(u => u.Id == doctorUserId);
        if (doctorUser == null)
            return NotFound(new ProblemDetails { Status = 404, Title = "Doctor user not found", Detail = $"User {doctorUserId} does not exist." });

        var storedRole = PasswordAndRoleHelper.ExtractStoredRole(doctorUser.Password);
        if (!string.Equals(storedRole, AppRoles.Doctor, StringComparison.OrdinalIgnoreCase))
        {
            return UnprocessableEntity(new ProblemDetails
            {
                Status = StatusCodes.Status422UnprocessableEntity,
                Title = "User is not a Doctor",
                Detail = $"User {doctorUserId} does not hold the Doctor role. Assign the Doctor role via PUT /api/admin/users/{doctorUserId}/role first."
            });
        }

        var alreadyLinked = await _db.PatientDoctors.AnyAsync(pd => pd.PatientId == patientId && pd.DoctorId == doctorUserId);
        if (alreadyLinked)
            return Conflict(new ProblemDetails { Status = 409, Title = "Already assigned", Detail = "This doctor is already assigned to the patient." });

        _db.PatientDoctors.Add(new PatientDoctorEntity { PatientId = patientId, DoctorId = doctorUserId });
        await _db.SaveChangesAsync();

        return CreatedAtAction(nameof(GetPatient), new { patientId }, new { patientId, doctorUserId, doctorName = doctorUser.Name });
    }

    /// <summary>
    /// Revokes a Doctor-Patient assignment (Patient_Doctors junction table). Restricted strictly to Admin.
    /// </summary>
    [HttpDelete("{patientId:int}/doctors/{doctorUserId:int}")]
    [Authorize(Roles = AppRoles.Admin)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> RevokeDoctor(int patientId, int doctorUserId)
    {
        var link = await _db.PatientDoctors
            .FirstOrDefaultAsync(pd => pd.PatientId == patientId && pd.DoctorId == doctorUserId);

        if (link == null)
        {
            return NotFound(new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "Doctor assignment not found",
                Detail = $"Doctor {doctorUserId} is not assigned to Patient {patientId}."
            });
        }

        _db.PatientDoctors.Remove(link);
        await _db.SaveChangesAsync();
        return NoContent();
    }

    /// <summary>
    /// Assigns an Accountability Buddy to a Patient (Patient_Buddies junction table).
    /// </summary>
    [HttpPost("{patientId:int}/buddies/{buddyUserId:int}")]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> AssignBuddy(int patientId, int buddyUserId)
    {
        var patientExists = await _db.Patients.AnyAsync(p => p.Id == patientId);
        if (!patientExists)
            return NotFound(new ProblemDetails { Status = 404, Title = "Patient not found", Detail = $"Patient {patientId} does not exist." });

        if (!await _accessService.CanCompleteOrProofActionAsync(User, patientId) && !PatientAccessService.IsAdmin(User))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Status = StatusCodes.Status403Forbidden,
                Title = "Access denied",
                Detail = "Only the patient, their assigned doctor, or an admin can assign an accountability buddy."
            });
        }

        var buddyUser = await _db.Users.FirstOrDefaultAsync(u => u.Id == buddyUserId);
        if (buddyUser == null)
            return NotFound(new ProblemDetails { Status = 404, Title = "Buddy user not found", Detail = $"User {buddyUserId} does not exist." });

        var alreadyLinked = await _db.PatientBuddies.AnyAsync(pb => pb.PatientId == patientId && pb.BuddyId == buddyUserId);
        if (alreadyLinked)
            return Conflict(new ProblemDetails { Status = 409, Title = "Already assigned", Detail = "This buddy is already assigned to the patient." });

        _db.PatientBuddies.Add(new PatientBuddyEntity { PatientId = patientId, BuddyId = buddyUserId });
        await _db.SaveChangesAsync();

        return CreatedAtAction(nameof(GetPatient), new { patientId }, new { patientId, buddyUserId, buddyName = buddyUser.Name });
    }

    /// <summary>
    /// Removes an Accountability Buddy from a Patient (Patient_Buddies junction table).
    /// Allowed for the Patient themselves, an assigned Doctor, or Admin.
    /// </summary>
    [HttpDelete("{patientId:int}/buddies/{buddyUserId:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> RevokeBuddy(int patientId, int buddyUserId)
    {
        var patientExists = await _db.Patients.AnyAsync(p => p.Id == patientId);
        if (!patientExists)
            return NotFound(new ProblemDetails { Status = 404, Title = "Patient not found", Detail = $"Patient {patientId} does not exist." });

        if (!await _accessService.CanCompleteOrProofActionAsync(User, patientId) && !PatientAccessService.IsAdmin(User))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Status = StatusCodes.Status403Forbidden,
                Title = "Access denied",
                Detail = "Only the patient, their assigned doctor, or an admin can remove an accountability buddy."
            });
        }

        var link = await _db.PatientBuddies
            .FirstOrDefaultAsync(pb => pb.PatientId == patientId && pb.BuddyId == buddyUserId);

        if (link == null)
        {
            return NotFound(new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "Buddy assignment not found",
                Detail = $"Buddy {buddyUserId} is not assigned to Patient {patientId}."
            });
        }

        _db.PatientBuddies.Remove(link);
        await _db.SaveChangesAsync();
        return NoContent();
    }

    private static PatientDto MapToDto(PatientEntity p, bool includeClinicalPhi) => new()
    {
        Id = p.Id,
        UserId = p.UserId,
        UserName = p.User.UserName,
        Name = p.User.Name,
        Notes = includeClinicalPhi ? p.Notes : null,
        Age = includeClinicalPhi ? p.Age : null,
        Weight = includeClinicalPhi ? p.Weight : null,
        Sex = includeClinicalPhi ? p.Sex : null,
        Height = includeClinicalPhi ? p.Height : null,
        Doctors = p.PatientDoctors.Select(pd => new SimpleUserSummaryDto
        {
            UserId = pd.DoctorId,
            UserName = pd.Doctor.UserName,
            Name = pd.Doctor.Name
        }).ToList(),
        Buddies = p.PatientBuddies.Select(pb => new SimpleUserSummaryDto
        {
            UserId = pb.BuddyId,
            UserName = pb.Buddy.UserName,
            Name = pb.Buddy.Name
        }).ToList(),
        Links = HypermediaService.ForPatient(p.Id)
    };
}
