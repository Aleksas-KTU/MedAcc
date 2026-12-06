using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Api.Services;

/// <summary>
/// Enforces Role-Based, Relationship/Ownership-Based, and Patient Information Security (PHI) Authorization.
/// Implements Separation of Duties (Admin manages roles/assignments, not clinical PHI)
/// and Data Minimization (Buddies see adherence/actions/proofs, not clinical diagnoses or biometrics).
/// </summary>
public class PatientAccessService
{
    private readonly AppDbContext _db;

    public PatientAccessService(AppDbContext db)
    {
        _db = db;
    }

    public static int? GetUserId(ClaimsPrincipal user)
    {
        var claim = user.FindFirst(ClaimTypes.NameIdentifier)?.Value
                    ?? user.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;

        return int.TryParse(claim, out int id) ? id : null;
    }

    public static string GetUserName(ClaimsPrincipal user) =>
        user.FindFirst("name")?.Value
        ?? user.FindFirst(ClaimTypes.Name)?.Value
        ?? user.FindFirst(JwtRegisteredClaimNames.UniqueName)?.Value
        ?? "User";

    public static bool IsAdmin(ClaimsPrincipal user) =>
        user.IsInRole(AppRoles.Admin);

    public static bool IsDoctor(ClaimsPrincipal user) =>
        user.IsInRole(AppRoles.Doctor);

    public static bool IsPatient(ClaimsPrincipal user) =>
        user.IsInRole(AppRoles.Patient);

    public static bool IsBuddy(ClaimsPrincipal user) =>
        user.IsInRole(AppRoles.Buddy);

    /// <summary>
    /// Clinical PHI Access (Biometrics, Medical Notes, Conditions, Courses of Treatment):
    /// Strictly limited to the Patient themselves (Patient.User_Id == userId)
    /// or an Admin-assigned Doctor (Doctor role + Patient_Doctors link).
    /// Denied for Buddies (data minimization) and Admins (separation of duties).
    /// </summary>
    public async Task<bool> CanViewPatientClinicalDataAsync(ClaimsPrincipal user, int patientId)
    {
        var userId = GetUserId(user);
        if (!userId.HasValue)
            return false;

        var isOwnPatient = await _db.Patients.AnyAsync(p => p.Id == patientId && p.UserId == userId.Value);
        if (isOwnPatient)
            return true;

        if (user.IsInRole(AppRoles.Doctor))
        {
            return await _db.PatientDoctors.AnyAsync(pd => pd.PatientId == patientId && pd.DoctorId == userId.Value);
        }

        return false;
    }

    /// <summary>
    /// Adherence Access (Scheduled Actions, Proofs, Comments, Dashboard adherence summary):
    /// Allowed for the Patient themselves, an assigned Doctor, or an assigned Buddy.
    /// Denied for Admins (separation of duties).
    /// </summary>
    public async Task<bool> CanViewPatientAdherenceAsync(ClaimsPrincipal user, int patientId)
    {
        if (await CanViewPatientClinicalDataAsync(user, patientId))
            return true;

        var userId = GetUserId(user);
        if (!userId.HasValue)
            return false;

        if (user.IsInRole(AppRoles.Buddy))
        {
            return await _db.PatientBuddies.AnyAsync(pb => pb.PatientId == patientId && pb.BuddyId == userId.Value);
        }

        return false;
    }

    /// <summary>
    /// Administrative Patient Identity Access (/api/patients with PHI redacted for non-clinical callers):
    /// Allowed for Admin, Patient (self), assigned Doctor, or assigned Buddy.
    /// </summary>
    public async Task<bool> CanViewPatientAdministrativeAsync(ClaimsPrincipal user, int patientId)
    {
        if (IsAdmin(user))
            return true;

        return await CanViewPatientAdherenceAsync(user, patientId);
    }

    /// <summary>
    /// Clinical Write Access (Conditions, Courses of Treatment, Scheduling Actions, Reminders):
    /// Strictly limited to an Admin-assigned Doctor linked in Patient_Doctors.
    /// Denied for Admins (separation of duties), Patients, and Buddies.
    /// </summary>
    public async Task<bool> CanManagePatientClinicalDataAsync(ClaimsPrincipal user, int patientId)
    {
        var userId = GetUserId(user);
        if (!userId.HasValue || !user.IsInRole(AppRoles.Doctor))
            return false;

        return await _db.PatientDoctors.AnyAsync(pd => pd.PatientId == patientId && pd.DoctorId == userId.Value);
    }

    /// <summary>
    /// Dose Execution & Photo Proof Access:
    /// Allowed only for the Patient themselves or an assigned Doctor.
    /// Denied for Buddies and Admins.
    /// </summary>
    public async Task<bool> CanCompleteOrProofActionAsync(ClaimsPrincipal user, int patientId)
    {
        var userId = GetUserId(user);
        if (!userId.HasValue)
            return false;

        var isOwnPatient = await _db.Patients.AnyAsync(p => p.Id == patientId && p.UserId == userId.Value);
        if (isOwnPatient)
            return true;

        if (user.IsInRole(AppRoles.Doctor))
        {
            return await _db.PatientDoctors.AnyAsync(pd => pd.PatientId == patientId && pd.DoctorId == userId.Value);
        }

        return false;
    }

    /// <summary>
    /// Comment Ownership Check:
    /// Strictly limited to the comment's original author (authorUserId == currentUserId).
    /// Prevents privilege escalation or tampering by other users, including Admins.
    /// </summary>
    public static bool CanModifyComment(ClaimsPrincipal user, CommentEntity comment)
    {
        var userId = GetUserId(user);
        if (!userId.HasValue)
            return false;

        var (authorUserId, _, _) = PasswordAndRoleHelper.ParseComment(comment.TextComent);
        return authorUserId.HasValue && authorUserId.Value == userId.Value;
    }

    /// <summary>
    /// Returns Patient IDs whose clinical PHI (Conditions, Treatments) the user is authorized to view.
    /// Empty for pure Buddies and pure Admins.
    /// </summary>
    public async Task<List<int>> GetClinicalPatientIdsAsync(ClaimsPrincipal user)
    {
        var userId = GetUserId(user);
        if (!userId.HasValue)
            return new List<int>();

        var ids = new HashSet<int>();

        var ownPatientIds = await _db.Patients
            .Where(p => p.UserId == userId.Value)
            .Select(p => p.Id)
            .ToListAsync();
        foreach (var id in ownPatientIds) ids.Add(id);

        if (user.IsInRole(AppRoles.Doctor))
        {
            var doctorPatientIds = await _db.PatientDoctors
                .Where(pd => pd.DoctorId == userId.Value)
                .Select(pd => pd.PatientId)
                .ToListAsync();
            foreach (var id in doctorPatientIds) ids.Add(id);
        }

        return ids.ToList();
    }

    /// <summary>
    /// Returns Patient IDs whose adherence records (Actions, Proofs, Comments, Reminders) the user is authorized to view.
    /// Includes Patient (self), assigned Doctors, and assigned Buddies. Empty for pure Admins.
    /// </summary>
    public async Task<List<int>> GetAdherencePatientIdsAsync(ClaimsPrincipal user)
    {
        var ids = new HashSet<int>(await GetClinicalPatientIdsAsync(user));
        var userId = GetUserId(user);
        if (!userId.HasValue)
            return ids.ToList();

        if (user.IsInRole(AppRoles.Buddy))
        {
            var buddyPatientIds = await _db.PatientBuddies
                .Where(pb => pb.BuddyId == userId.Value)
                .Select(pb => pb.PatientId)
                .ToListAsync();
            foreach (var id in buddyPatientIds) ids.Add(id);
        }

        return ids.ToList();
    }

    /// <summary>
    /// Returns Patient IDs visible in administrative /api/patients listing (null = unrestricted for Admin).
    /// Non-clinical callers receive redacted administrative summaries without PHI fields.
    /// </summary>
    public async Task<List<int>?> GetAccessiblePatientIdsAsync(ClaimsPrincipal user)
    {
        if (IsAdmin(user))
            return null;

        return await GetAdherencePatientIdsAsync(user);
    }
}
