using Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Api;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<UserEntity> Users => Set<UserEntity>();
    public DbSet<PatientEntity> Patients => Set<PatientEntity>();
    public DbSet<PatientDoctorEntity> PatientDoctors => Set<PatientDoctorEntity>();
    public DbSet<PatientBuddyEntity> PatientBuddies => Set<PatientBuddyEntity>();
    public DbSet<ConditionEntity> Conditions => Set<ConditionEntity>();
    public DbSet<CourseOfTreatmentEntity> CoursesOfTreatment => Set<CourseOfTreatmentEntity>();
    public DbSet<DrugEntity> Drugs => Set<DrugEntity>();
    public DbSet<ActionEntity> Actions => Set<ActionEntity>();
    public DbSet<CommentEntity> Comments => Set<CommentEntity>();
    public DbSet<ProofEntity> Proofs => Set<ProofEntity>();
    public DbSet<ReminderEntity> Reminders => Set<ReminderEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.HasPostgresEnum<StatusEnum>("status_enum");
        modelBuilder.HasPostgresEnum<ReminderTypeEnum>("reminder_type_enum");

        // 2. User Table
        modelBuilder.Entity<UserEntity>(entity =>
        {
            entity.ToTable("User");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("Id");
            entity.Property(e => e.UserName).HasColumnName("User_name").HasMaxLength(255).IsRequired();
            entity.HasIndex(e => e.UserName).IsUnique();
            entity.Property(e => e.Password).HasColumnName("Password").HasMaxLength(255).IsRequired();
            entity.Property(e => e.Name).HasColumnName("Name").HasMaxLength(255).IsRequired();
        });

        // 3. Patient Table
        modelBuilder.Entity<PatientEntity>(entity =>
        {
            entity.ToTable("Patient");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("Id");
            entity.Property(e => e.UserId).HasColumnName("User_Id").IsRequired();
            entity.HasIndex(e => e.UserId).IsUnique();
            entity.Property(e => e.Notes).HasColumnName("Notes");
            entity.Property(e => e.Age).HasColumnName("Age");
            entity.Property(e => e.Weight).HasColumnName("Weight").HasPrecision(5, 2);
            entity.Property(e => e.Sex).HasColumnName("Sex").HasMaxLength(50);
            entity.Property(e => e.Height).HasColumnName("Height").HasPrecision(5, 2);

            entity.HasOne(e => e.User)
                .WithOne(u => u.PatientProfile)
                .HasForeignKey<PatientEntity>(e => e.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // 4. Junction Tables for Doctor and Buddy Relationships
        modelBuilder.Entity<PatientDoctorEntity>(entity =>
        {
            entity.ToTable("Patient_Doctors");
            entity.HasKey(e => new { e.PatientId, e.DoctorId });
            entity.Property(e => e.PatientId).HasColumnName("Patient_Id");
            entity.Property(e => e.DoctorId).HasColumnName("Doctor_Id");

            entity.HasOne(e => e.Patient)
                .WithMany(p => p.PatientDoctors)
                .HasForeignKey(e => e.PatientId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.Doctor)
                .WithMany(u => u.DoctorPatients)
                .HasForeignKey(e => e.DoctorId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PatientBuddyEntity>(entity =>
        {
            entity.ToTable("Patient_Buddies");
            entity.HasKey(e => new { e.PatientId, e.BuddyId });
            entity.Property(e => e.PatientId).HasColumnName("Patient_Id");
            entity.Property(e => e.BuddyId).HasColumnName("Buddy_Id");

            entity.HasOne(e => e.Patient)
                .WithMany(p => p.PatientBuddies)
                .HasForeignKey(e => e.PatientId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.Buddy)
                .WithMany(u => u.BuddyPatients)
                .HasForeignKey(e => e.BuddyId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // 5. Condition Table
        modelBuilder.Entity<ConditionEntity>(entity =>
        {
            entity.ToTable("Condition");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("Id");
            entity.Property(e => e.PatientId).HasColumnName("Patient_Id").IsRequired();
            entity.Property(e => e.Name).HasColumnName("Name").HasMaxLength(255).IsRequired();
            entity.Property(e => e.Note).HasColumnName("Note");
            entity.Property(e => e.Status).HasColumnName("Status").HasColumnType("status_enum").HasDefaultValue(StatusEnum.Active).IsRequired();

            entity.HasOne(e => e.Patient)
                .WithMany(p => p.Conditions)
                .HasForeignKey(e => e.PatientId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // 6. Course of Treatment Table
        modelBuilder.Entity<CourseOfTreatmentEntity>(entity =>
        {
            entity.ToTable("Course_of_treatment");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("Id");
            entity.Property(e => e.ConditionId).HasColumnName("Condition_Id").IsRequired();
            entity.Property(e => e.Name).HasColumnName("Name").HasMaxLength(255).IsRequired();
            entity.Property(e => e.Note).HasColumnName("Note");
            entity.Property(e => e.Status).HasColumnName("Status").HasColumnType("status_enum").HasDefaultValue(StatusEnum.Active).IsRequired();
            entity.Property(e => e.StartDate).HasColumnName("StartDate").HasColumnType("timestamp without time zone").IsRequired();
            entity.Property(e => e.EndDate).HasColumnName("EndDate").HasColumnType("timestamp without time zone");
            entity.Property(e => e.IsProofRequired).HasColumnName("Is_Proof_Required").HasDefaultValue(false).IsRequired();

            entity.HasOne(e => e.Condition)
                .WithMany(c => c.CoursesOfTreatment)
                .HasForeignKey(e => e.ConditionId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // 7. Drug Catalog Table
        modelBuilder.Entity<DrugEntity>(entity =>
        {
            entity.ToTable("Drug");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("Id");
            entity.Property(e => e.Name).HasColumnName("Name").HasMaxLength(255).IsRequired();
            entity.Property(e => e.MakeUp).HasColumnName("MakeUp");
        });

        // 8. Action Table
        modelBuilder.Entity<ActionEntity>(entity =>
        {
            entity.ToTable("Action");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("Id");
            entity.Property(e => e.CourseOfTreatmentId).HasColumnName("Course_of_treatment_Id").IsRequired();
            entity.Property(e => e.DrugId).HasColumnName("Drug_Id");
            entity.Property(e => e.Date).HasColumnName("Date").HasColumnType("timestamp without time zone").IsRequired();
            entity.Property(e => e.Completed).HasColumnName("Completed").HasDefaultValue(false).IsRequired();
            entity.Property(e => e.Instruction).HasColumnName("Instruction");

            entity.HasOne(e => e.CourseOfTreatment)
                .WithMany(c => c.Actions)
                .HasForeignKey(e => e.CourseOfTreatmentId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.Drug)
                .WithMany(d => d.Actions)
                .HasForeignKey(e => e.DrugId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        // 9. Comment Table
        modelBuilder.Entity<CommentEntity>(entity =>
        {
            entity.ToTable("Comment");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("Id");
            entity.Property(e => e.ActionId).HasColumnName("Action_Id").IsRequired();
            entity.Property(e => e.TextComent).HasColumnName("TextComent").IsRequired();
            entity.Property(e => e.Date).HasColumnName("Date").HasColumnType("timestamp without time zone").IsRequired();

            entity.HasOne(e => e.Action)
                .WithMany(a => a.Comments)
                .HasForeignKey(e => e.ActionId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // 10. Proof Table
        modelBuilder.Entity<ProofEntity>(entity =>
        {
            entity.ToTable("Proof");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("Id");
            entity.Property(e => e.ActionId).HasColumnName("Action_Id").IsRequired();
            entity.HasIndex(e => e.ActionId).IsUnique();
            entity.Property(e => e.FotoProof).HasColumnName("FotoProof").HasMaxLength(512).IsRequired();

            entity.HasOne(e => e.Action)
                .WithOne(a => a.Proof)
                .HasForeignKey<ProofEntity>(e => e.ActionId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // 11. Reminder Table
        modelBuilder.Entity<ReminderEntity>(entity =>
        {
            entity.ToTable("Reminder");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("Id");
            entity.Property(e => e.ActionId).HasColumnName("Action_Id").IsRequired();
            entity.Property(e => e.RecipientUserId).HasColumnName("Recipient_User_Id").IsRequired();
            entity.Property(e => e.TargetTime).HasColumnName("Target_Time").HasColumnType("timestamp without time zone").IsRequired();
            entity.Property(e => e.Type).HasColumnName("Type").HasColumnType("reminder_type_enum").IsRequired();
            entity.Property(e => e.IsSent).HasColumnName("Is_Sent").HasDefaultValue(false).IsRequired();
            entity.Property(e => e.IsCancelled).HasColumnName("Is_Cancelled").HasDefaultValue(false).IsRequired();
            entity.Property(e => e.SentAt).HasColumnName("Sent_At").HasColumnType("timestamp without time zone");

            entity.HasOne(e => e.Action)
                .WithMany(a => a.Reminders)
                .HasForeignKey(e => e.ActionId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.RecipientUser)
                .WithMany(u => u.Reminders)
                .HasForeignKey(e => e.RecipientUserId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}
