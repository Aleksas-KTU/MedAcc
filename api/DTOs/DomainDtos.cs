using System.ComponentModel.DataAnnotations;
using Api.Models;

namespace Api.DTOs;

// ==================== PATIENT DTOs ====================
public class CreatePatientRequest
{
    [Required]
    public int UserId { get; set; }
    public string? Notes { get; set; }
    [Range(0, 130, ErrorMessage = "Age must be between 0 and 130.")]
    public int? Age { get; set; }
    [Range(1, 500, ErrorMessage = "Weight must be between 1 and 500 kg.")]
    public decimal? Weight { get; set; }
    [StringLength(50)]
    public string? Sex { get; set; }
    [Range(20, 300, ErrorMessage = "Height must be between 20 and 300 cm.")]
    public decimal? Height { get; set; }
}

public class UpdatePatientRequest
{
    public string? Notes { get; set; }
    [Range(0, 130, ErrorMessage = "Age must be between 0 and 130.")]
    public int? Age { get; set; }
    [Range(1, 500, ErrorMessage = "Weight must be between 1 and 500 kg.")]
    public decimal? Weight { get; set; }
    [StringLength(50)]
    public string? Sex { get; set; }
    [Range(20, 300, ErrorMessage = "Height must be between 20 and 300 cm.")]
    public decimal? Height { get; set; }
}

public class SimpleUserSummaryDto
{
    public int UserId { get; set; }
    public string UserName { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
}

public class PatientDto
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public string UserName { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Notes { get; set; }
    public int? Age { get; set; }
    public decimal? Weight { get; set; }
    public string? Sex { get; set; }
    public decimal? Height { get; set; }
    public List<SimpleUserSummaryDto> Doctors { get; set; } = new();
    public List<SimpleUserSummaryDto> Buddies { get; set; } = new();
    public List<LinkDto> Links { get; set; } = new();
}

// ==================== CONDITION DTOs ====================
public class CreateConditionRequest
{
    public int? PatientId { get; set; }

    [Required(ErrorMessage = "Condition Name is required.")]
    [StringLength(255, MinimumLength = 2, ErrorMessage = "Condition Name must be between 2 and 255 characters.")]
    public string Name { get; set; } = string.Empty;

    public string? Note { get; set; }
    public StatusEnum Status { get; set; } = StatusEnum.Active;
}

public class UpdateConditionRequest
{
    [Required(ErrorMessage = "Condition Name is required.")]
    [StringLength(255, MinimumLength = 2, ErrorMessage = "Condition Name must be between 2 and 255 characters.")]
    public string Name { get; set; } = string.Empty;

    public string? Note { get; set; }
    public StatusEnum Status { get; set; } = StatusEnum.Active;
}

public class ConditionDto
{
    public int Id { get; set; }
    public int PatientId { get; set; }
    public string? PatientName { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Note { get; set; }
    public StatusEnum Status { get; set; }
    public int TreatmentsCount { get; set; }
    public List<LinkDto> Links { get; set; } = new();
}

// ==================== COURSE OF TREATMENT DTOs ====================
public class CreateTreatmentRequest
{
    public int? ConditionId { get; set; }

    [Required(ErrorMessage = "Treatment Name is required.")]
    [StringLength(255, MinimumLength = 2, ErrorMessage = "Treatment Name must be between 2 and 255 characters.")]
    public string Name { get; set; } = string.Empty;

    public string? Note { get; set; }
    public StatusEnum Status { get; set; } = StatusEnum.Active;

    [Required(ErrorMessage = "StartDate is required.")]
    public DateTime? StartDate { get; set; }

    public DateTime? EndDate { get; set; }
    public bool IsProofRequired { get; set; }
}

public class UpdateTreatmentRequest
{
    [Required(ErrorMessage = "Treatment Name is required.")]
    [StringLength(255, MinimumLength = 2, ErrorMessage = "Treatment Name must be between 2 and 255 characters.")]
    public string Name { get; set; } = string.Empty;

    public string? Note { get; set; }
    public StatusEnum Status { get; set; } = StatusEnum.Active;

    [Required(ErrorMessage = "StartDate is required.")]
    public DateTime? StartDate { get; set; }

    public DateTime? EndDate { get; set; }
    public bool IsProofRequired { get; set; }
}

public class TreatmentDto
{
    public int Id { get; set; }
    public int ConditionId { get; set; }
    public string? ConditionName { get; set; }
    public int PatientId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Note { get; set; }
    public StatusEnum Status { get; set; }
    public DateTime StartDate { get; set; }
    public DateTime? EndDate { get; set; }
    public bool IsProofRequired { get; set; }
    public int ActionsCount { get; set; }
    public List<LinkDto> Links { get; set; } = new();
}

// ==================== DRUG DTOs ====================
public class CreateDrugRequest
{
    [Required(ErrorMessage = "Drug Name is required.")]
    [StringLength(255, MinimumLength = 2, ErrorMessage = "Drug Name must be between 2 and 255 characters.")]
    public string Name { get; set; } = string.Empty;

    [Required(ErrorMessage = "MakeUp (composition) is required.")]
    [MinLength(3, ErrorMessage = "MakeUp must be at least 3 characters.")]
    public string? MakeUp { get; set; }
}

public class UpdateDrugRequest
{
    [Required(ErrorMessage = "Drug Name is required.")]
    [StringLength(255, MinimumLength = 2, ErrorMessage = "Drug Name must be between 2 and 255 characters.")]
    public string Name { get; set; } = string.Empty;

    [Required(ErrorMessage = "MakeUp (composition) is required.")]
    [MinLength(3, ErrorMessage = "MakeUp must be at least 3 characters.")]
    public string? MakeUp { get; set; }
}

public class DrugDto
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? MakeUp { get; set; }
    public List<LinkDto> Links { get; set; } = new();
}

// ==================== ACTION (MEDICATION DOSE) DTOs ====================
public class CreateActionRequest
{
    public int? CourseOfTreatmentId { get; set; }
    public int? DrugId { get; set; }

    [Required(ErrorMessage = "Scheduled Date/Time is required.")]
    public DateTime? Date { get; set; }

    public bool Completed { get; set; }

    [Required(ErrorMessage = "Instruction is required.")]
    [StringLength(1000, MinimumLength = 3, ErrorMessage = "Instruction must be between 3 and 1000 characters.")]
    public string? Instruction { get; set; }

    /// <summary>
    /// Optional FotoProof URL if creating/completing an action with proof attached.
    /// </summary>
    public string? FotoProof { get; set; }
}

public class UpdateActionRequest
{
    public int? DrugId { get; set; }

    [Required(ErrorMessage = "Scheduled Date/Time is required.")]
    public DateTime? Date { get; set; }

    public bool Completed { get; set; }

    [Required(ErrorMessage = "Instruction is required.")]
    [StringLength(1000, MinimumLength = 3, ErrorMessage = "Instruction must be between 3 and 1000 characters.")]
    public string? Instruction { get; set; }

    public string? FotoProof { get; set; }
}

public class ActionDto
{
    public int Id { get; set; }
    public int CourseOfTreatmentId { get; set; }
    public string? CourseOfTreatmentName { get; set; }
    public int ConditionId { get; set; }
    public int PatientId { get; set; }
    public int? DrugId { get; set; }
    public string? DrugName { get; set; }
    public DateTime Date { get; set; }
    public bool Completed { get; set; }
    public string? Instruction { get; set; }
    public bool IsProofRequired { get; set; }
    public string? FotoProof { get; set; }
    public int CommentsCount { get; set; }
    public List<LinkDto> Links { get; set; } = new();
}

// ==================== COMMENT DTOs ====================
public class CreateCommentRequest
{
    public int? ActionId { get; set; }

    [Required(ErrorMessage = "TextComment is required.")]
    [StringLength(2000, MinimumLength = 2, ErrorMessage = "TextComment must be between 2 and 2000 characters.")]
    public string TextComment { get; set; } = string.Empty;
}

public class UpdateCommentRequest
{
    [Required(ErrorMessage = "TextComment is required.")]
    [StringLength(2000, MinimumLength = 2, ErrorMessage = "TextComment must be between 2 and 2000 characters.")]
    public string TextComment { get; set; } = string.Empty;
}

public class CommentDto
{
    public int Id { get; set; }
    public int ActionId { get; set; }
    public int? AuthorUserId { get; set; }
    public string? AuthorName { get; set; }
    public string TextComment { get; set; } = string.Empty;
    public DateTime Date { get; set; }
    public List<LinkDto> Links { get; set; } = new();
}

// ==================== PROOF DTOs ====================
public class CreateProofRequest
{
    public int? ActionId { get; set; }

    [Required(ErrorMessage = "FotoProof URL is required.")]
    [StringLength(512, MinimumLength = 5, ErrorMessage = "FotoProof URL must be between 5 and 512 characters.")]
    public string FotoProof { get; set; } = string.Empty;
}

public class UpdateProofRequest
{
    [Required(ErrorMessage = "FotoProof URL is required.")]
    [StringLength(512, MinimumLength = 5, ErrorMessage = "FotoProof URL must be between 5 and 512 characters.")]
    public string FotoProof { get; set; } = string.Empty;
}

public class ProofDto
{
    public int Id { get; set; }
    public int ActionId { get; set; }
    public string FotoProof { get; set; } = string.Empty;
    public List<LinkDto> Links { get; set; } = new();
}

// ==================== REMINDER DTOs ====================
public class CreateReminderRequest
{
    public int? ActionId { get; set; }

    [Required(ErrorMessage = "RecipientUserId is required.")]
    public int? RecipientUserId { get; set; }

    [Required(ErrorMessage = "TargetTime is required.")]
    public DateTime? TargetTime { get; set; }

    [Required(ErrorMessage = "Reminder Type is required.")]
    public ReminderTypeEnum Type { get; set; }
}

public class UpdateReminderRequest
{
    [Required(ErrorMessage = "TargetTime is required.")]
    public DateTime? TargetTime { get; set; }

    [Required(ErrorMessage = "Reminder Type is required.")]
    public ReminderTypeEnum Type { get; set; }

    public bool IsSent { get; set; }
    public bool IsCancelled { get; set; }
    public DateTime? SentAt { get; set; }
}

public class ReminderDto
{
    public int Id { get; set; }
    public int ActionId { get; set; }
    public int RecipientUserId { get; set; }
    public string? RecipientName { get; set; }
    public DateTime TargetTime { get; set; }
    public ReminderTypeEnum Type { get; set; }
    public bool IsSent { get; set; }
    public bool IsCancelled { get; set; }
    public DateTime? SentAt { get; set; }
    public List<LinkDto> Links { get; set; } = new();
}

// ==================== COMPOSITE DASHBOARD DTO (Lab 1 Multi-Entity Resource) ====================
public class AdherenceMetricsDto
{
    public int TotalScheduledActions { get; set; }
    public int CompletedActions { get; set; }
    public int OverdueMissedActions { get; set; }
    public int UpcomingActions { get; set; }
    public double AdherenceRatePercent { get; set; }
    public int ProofsUploadedCount { get; set; }
    public int ActiveRemindersCount { get; set; }
}

public class PatientDashboardDto
{
    public PatientDto Patient { get; set; } = null!;
    public int ActiveConditionsCount { get; set; }
    public int ResolvedConditionsCount { get; set; }
    public int ActiveTreatmentsCount { get; set; }
    public AdherenceMetricsDto AdherenceMetrics { get; set; } = null!;
    public List<ConditionDto> ActiveConditions { get; set; } = new();
    public List<TreatmentDto> ActiveTreatments { get; set; } = new();
    public List<ActionDto> RecentAndUpcomingActions { get; set; } = new();
    public List<ReminderDto> PendingReminders { get; set; } = new();
    public List<LinkDto> Links { get; set; } = new();
}
