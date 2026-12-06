using Api.DTOs;
using Api.Models;
using Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Api.Controllers;

/// <summary>
/// Admin-only user and role governance endpoints (Separation of Duties: manages accounts/roles without accessing clinical PHI).
/// </summary>
[ApiController]
[Route("api/admin/users")]
[Authorize(Roles = AppRoles.Admin)]
[Produces("application/json")]
public class AdminUsersController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly JwtTokenService _jwtService;

    public AdminUsersController(AppDbContext db, JwtTokenService jwtService)
    {
        _db = db;
        _jwtService = jwtService;
    }

    /// <summary>
    /// Lists registered users and their derived roles (no password hashes or clinical PHI exposed).
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(PagedResponse<AdminUserSummaryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedResponse<AdminUserSummaryDto>>> GetUsers(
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

        var query = _db.Users
            .Include(u => u.PatientProfile)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(u =>
                u.UserName.ToLower().Contains(term) ||
                u.Name.ToLower().Contains(term));
        }

        var totalCount = await query.CountAsync();
        var users = await query
            .OrderBy(u => u.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        var dtos = new List<AdminUserSummaryDto>(users.Count);
        foreach (var user in users)
        {
            var roles = await PasswordAndRoleHelper.GetUserRolesAsync(_db, user);
            dtos.Add(MapToDto(user, roles));
        }

        return Ok(HypermediaService.CreatePagedResponse(Response, dtos, page, pageSize, totalCount, "/api/admin/users"));
    }

    /// <summary>
    /// Assigns or changes a user's primary role (Doctor, Patient, Buddy, Admin). Restricted to Admin.
    /// Immediately invalidates the user's active JWT and Refresh tokens so role changes take effect on the next request.
    /// </summary>
    [HttpPut("{userId:int}/role")]
    [ProducesResponseType(typeof(AdminUserSummaryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<AdminUserSummaryDto>> AssignRole(int userId, [FromBody] AssignRoleRequest request)
    {
        var requestedRole = request.Role.Trim();
        if (!AppRoles.All.Contains(requestedRole, StringComparer.OrdinalIgnoreCase))
        {
            return UnprocessableEntity(new ProblemDetails
            {
                Status = StatusCodes.Status422UnprocessableEntity,
                Title = "Invalid role specified",
                Detail = $"Role must be one of: {string.Join(", ", AppRoles.All)}."
            });
        }

        var currentAdminId = PatientAccessService.GetUserId(User);
        var normalizedRole = PasswordAndRoleHelper.NormalizeRole(requestedRole);

        if (currentAdminId.HasValue && currentAdminId.Value == userId &&
            !string.Equals(normalizedRole, AppRoles.Admin, StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Cannot self-demote",
                Detail = "An administrator cannot remove their own Admin role."
            });
        }

        var user = await _db.Users
            .Include(u => u.PatientProfile)
            .FirstOrDefaultAsync(u => u.Id == userId);

        if (user == null)
        {
            return NotFound(new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "User not found",
                Detail = $"User with ID {userId} was not found."
            });
        }

        user.Password = PasswordAndRoleHelper.UpdateStoredRole(user.Password, normalizedRole);

        // If revoking Doctor role, remove all active Patient_Doctors links for this user
        if (!string.Equals(normalizedRole, AppRoles.Doctor, StringComparison.OrdinalIgnoreCase))
        {
            var doctorLinks = await _db.PatientDoctors
                .Where(pd => pd.DoctorId == user.Id)
                .ToListAsync();

            if (doctorLinks.Count > 0)
            {
                _db.PatientDoctors.RemoveRange(doctorLinks);
            }
        }

        // If assigning Patient role and user has no Patient profile yet, create a minimal Patient row
        if (string.Equals(normalizedRole, AppRoles.Patient, StringComparison.OrdinalIgnoreCase) &&
            user.PatientProfile == null)
        {
            var patient = new PatientEntity
            {
                UserId = user.Id,
                Notes = null,
                Age = null,
                Weight = null,
                Sex = null,
                Height = null
            };
            _db.Patients.Add(patient);
            user.PatientProfile = patient;
        }

        await _db.SaveChangesAsync();

        // Force re-authentication so old JWTs with stale roles cannot be reused
        _jwtService.InvalidateAllUserSessions(user.Id);

        var updatedRoles = await PasswordAndRoleHelper.GetUserRolesAsync(_db, user);
        return Ok(MapToDto(user, updatedRoles));
    }

    private static AdminUserSummaryDto MapToDto(UserEntity u, List<string> roles) => new()
    {
        Id = u.Id,
        UserName = u.UserName,
        Name = u.Name,
        Roles = roles,
        PatientId = u.PatientProfile?.Id,
        Links =
        [
            new($"/api/admin/users/{u.Id}/role", "assign-role", "PUT"),
            new("/api/admin/users", "collection", "GET")
        ]
    };
}
