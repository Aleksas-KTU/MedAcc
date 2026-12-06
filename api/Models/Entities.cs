namespace Api.Models;

public class UserEntity
{
    public int Id { get; set; }
    public string UserName { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;

    public PatientEntity? PatientProfile { get; set; }
    public ICollection<PatientDoctorEntity> DoctorPatients { get; set; } = new List<PatientDoctorEntity>();
    public ICollection<PatientBuddyEntity> BuddyPatients { get; set; } = new List<PatientBuddyEntity>();
    public ICollection<ReminderEntity> Reminders { get; set; } = new List<ReminderEntity>();
}

public class PatientEntity
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public string? Notes { get; set; }
    public int? Age { get; set; }
    public decimal? Weight { get; set; }
    public string? Sex { get; set; }
    public decimal? Height { get; set; }

    public UserEntity User { get; set; } = null!;
    public ICollection<PatientDoctorEntity> PatientDoctors { get; set; } = new List<PatientDoctorEntity>();
    public ICollection<PatientBuddyEntity> PatientBuddies { get; set; } = new List<PatientBuddyEntity>();
    public ICollection<ConditionEntity> Conditions { get; set; } = new List<ConditionEntity>();
}

public class PatientDoctorEntity
{
    public int PatientId { get; set; }
    public int DoctorId { get; set; }

    public PatientEntity Patient { get; set; } = null!;
    public UserEntity Doctor { get; set; } = null!;
}

public class PatientBuddyEntity
{
    public int PatientId { get; set; }
    public int BuddyId { get; set; }

    public PatientEntity Patient { get; set; } = null!;
    public UserEntity Buddy { get; set; } = null!;
}

public class ConditionEntity
{
    public int Id { get; set; }
    public int PatientId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Note { get; set; }
    public StatusEnum Status { get; set; } = StatusEnum.Active;

    public PatientEntity Patient { get; set; } = null!;
    public ICollection<CourseOfTreatmentEntity> CoursesOfTreatment { get; set; } = new List<CourseOfTreatmentEntity>();
}

public class CourseOfTreatmentEntity
{
    public int Id { get; set; }
    public int ConditionId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Note { get; set; }
    public StatusEnum Status { get; set; } = StatusEnum.Active;
    public DateTime StartDate { get; set; }
    public DateTime? EndDate { get; set; }
    public bool IsProofRequired { get; set; }

    public ConditionEntity Condition { get; set; } = null!;
    public ICollection<ActionEntity> Actions { get; set; } = new List<ActionEntity>();
}

public class DrugEntity
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? MakeUp { get; set; }

    public ICollection<ActionEntity> Actions { get; set; } = new List<ActionEntity>();
}

public class ActionEntity
{
    public int Id { get; set; }
    public int CourseOfTreatmentId { get; set; }
    public int? DrugId { get; set; }
    public DateTime Date { get; set; }
    public bool Completed { get; set; }
    public string? Instruction { get; set; }

    public CourseOfTreatmentEntity CourseOfTreatment { get; set; } = null!;
    public DrugEntity? Drug { get; set; }
    public ICollection<CommentEntity> Comments { get; set; } = new List<CommentEntity>();
    public ProofEntity? Proof { get; set; }
    public ICollection<ReminderEntity> Reminders { get; set; } = new List<ReminderEntity>();
}

public class CommentEntity
{
    public int Id { get; set; }
    public int ActionId { get; set; }
    public string TextComent { get; set; } = string.Empty;
    public DateTime Date { get; set; } = DateTime.UtcNow;

    public ActionEntity Action { get; set; } = null!;
}

public class ProofEntity
{
    public int Id { get; set; }
    public int ActionId { get; set; }
    public string FotoProof { get; set; } = string.Empty;

    public ActionEntity Action { get; set; } = null!;
}

public class ReminderEntity
{
    public int Id { get; set; }
    public int ActionId { get; set; }
    public int RecipientUserId { get; set; }
    public DateTime TargetTime { get; set; }
    public ReminderTypeEnum Type { get; set; }
    public bool IsSent { get; set; }
    public bool IsCancelled { get; set; }
    public DateTime? SentAt { get; set; }

    public ActionEntity Action { get; set; } = null!;
    public UserEntity RecipientUser { get; set; } = null!;
}
