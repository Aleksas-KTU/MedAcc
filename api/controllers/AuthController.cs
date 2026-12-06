using System.IdentityModel.Tokens.Jwt;
using Api.DTOs;
using Api.Models;
using Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Api.Controllers;

[ApiController]
[Route("api/auth")]
[Produces("application/json")]
public class AuthController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly JwtTokenService _jwtService;
    private readonly TwoFactorService _twoFactorService;

    public AuthController(AppDbContext db, JwtTokenService jwtService, TwoFactorService twoFactorService)
    {
        _db = db;
        _jwtService = jwtService;
        _twoFactorService = twoFactorService;
    }

    /// <summary>
    /// Registers a new user account with a self-registrable role (Patient or Buddy).
    /// Privileged roles (Doctor, Admin) cannot be self-registered and must be assigned by an Admin.
    /// If Role is Patient, automatically creates the linked Patient profile record.
    /// </summary>
    [HttpPost("register")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(AuthResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<AuthResponse>> Register([FromBody] RegisterRequest request)
    {
        var requestedRole = request.Role.Trim();
        if (!AppRoles.All.Contains(requestedRole, StringComparer.OrdinalIgnoreCase))
        {
            return UnprocessableEntity(new ProblemDetails
            {
                Status = StatusCodes.Status422UnprocessableEntity,
                Title = "Invalid role specified",
                Detail = $"Role must be one of: {string.Join(", ", AppRoles.SelfRegistrable)}."
            });
        }

        if (AppRoles.Privileged.Contains(requestedRole, StringComparer.OrdinalIgnoreCase))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Status = StatusCodes.Status403Forbidden,
                Title = "Privileged role cannot be self-registered",
                Detail = $"The '{PasswordAndRoleHelper.NormalizeRole(requestedRole)}' role cannot be self-registered. Register as Patient or Buddy and request an Admin to assign the role."
            });
        }

        var normalizedUserName = request.UserName.Trim();
        var exists = await _db.Users.AnyAsync(u => u.UserName.ToLower() == normalizedUserName.ToLower());
        if (exists)
        {
            return Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "Username already exists",
                Detail = $"A user with username '{normalizedUserName}' is already registered."
            });
        }

        var primaryRole = PasswordAndRoleHelper.NormalizeRole(request.Role);
        var user = new UserEntity
        {
            UserName = normalizedUserName,
            Password = PasswordAndRoleHelper.HashPasswordWithRole(request.Password, primaryRole),
            Name = request.Name.Trim()
        };

        _db.Users.Add(user);
        await _db.SaveChangesAsync();

        int? patientId = null;
        if (string.Equals(primaryRole, AppRoles.Patient, StringComparison.OrdinalIgnoreCase))
        {
            var patient = new PatientEntity
            {
                UserId = user.Id,
                Notes = request.Notes ?? "Naujai užregistruotas pacientas.",
                Age = request.Age ?? 30,
                Weight = request.Weight ?? 70.0m,
                Sex = request.Sex ?? "Unspecified",
                Height = request.Height ?? 175.0m
            };
            _db.Patients.Add(patient);
            await _db.SaveChangesAsync();
            patientId = patient.Id;
        }

        var roles = await PasswordAndRoleHelper.GetUserRolesAsync(_db, user);
        var tokens = _jwtService.GenerateTokenPair(user, roles, patientId);
        JwtTokenService.SetTokenCookies(Response, tokens);

        var response = BuildAuthResponse(user, roles, patientId, tokens);
        return CreatedAtAction(nameof(GetCurrentUser), null, response);
    }

    /// <summary>
    /// Authenticates a user and returns a short-lived JWT Access Token and long-lived Refresh Token,
    /// or a 2FA challenge if Two-Factor Authentication is enabled on the account.
    /// Also sets HttpOnly + Secure cookies.
    /// </summary>
    [HttpPost("login")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(AuthResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(TwoFactorChallengeResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Login([FromBody] LoginRequest request)
    {
        var user = await _db.Users
            .Include(u => u.PatientProfile)
            .FirstOrDefaultAsync(u => u.UserName.ToLower() == request.UserName.Trim().ToLower());

        if (user == null || !PasswordAndRoleHelper.VerifyPassword(request.Password, user.Password))
        {
            return Unauthorized(new ProblemDetails
            {
                Status = StatusCodes.Status401Unauthorized,
                Title = "Invalid credentials",
                Detail = "The provided username or password is incorrect."
            });
        }

        if (_twoFactorService.IsEnabled(user.Id))
        {
            var (twoFactorToken, expiresAtUtc) = _twoFactorService.CreateLoginChallenge(user.Id);
            return Ok(new TwoFactorChallengeResponse
            {
                RequiresTwoFactor = true,
                TwoFactorToken = twoFactorToken,
                ExpiresAtUtc = expiresAtUtc,
                Message = "Two-factor authentication is enabled. Submit the 6-digit TOTP code from your authenticator app to /api/auth/2fa/verify.",
                Links =
                [
                    new("/api/auth/2fa/verify", "verify-2fa", "POST")
                ]
            });
        }

        var roles = await PasswordAndRoleHelper.GetUserRolesAsync(_db, user);
        var patientId = user.PatientProfile?.Id;
        var tokens = _jwtService.GenerateTokenPair(user, roles, patientId);

        JwtTokenService.SetTokenCookies(Response, tokens);

        return Ok(BuildAuthResponse(user, roles, patientId, tokens));
    }

    /// <summary>
    /// Exchanges a valid Refresh Token for a new JWT Access Token and rotated Refresh Token.
    /// </summary>
    [HttpPost("refresh")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(AuthResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<AuthResponse>> Refresh([FromBody] RefreshTokenRequest? request)
    {
        var tokenString = request?.RefreshToken;
        if (string.IsNullOrWhiteSpace(tokenString))
        {
            Request.Cookies.TryGetValue("refresh_token", out tokenString);
        }

        if (string.IsNullOrWhiteSpace(tokenString))
        {
            return Unauthorized(new ProblemDetails
            {
                Status = StatusCodes.Status401Unauthorized,
                Title = "Missing refresh token",
                Detail = "Provide a valid refreshToken in the request body or 'refresh_token' HttpOnly cookie."
            });
        }

        var existingRecord = _jwtService.GetRefreshToken(tokenString);
        if (existingRecord == null || !existingRecord.IsActive)
        {
            return Unauthorized(new ProblemDetails
            {
                Status = StatusCodes.Status401Unauthorized,
                Title = "Invalid or expired refresh token",
                Detail = "The refresh token has expired or has been revoked on logout."
            });
        }

        var user = await _db.Users
            .Include(u => u.PatientProfile)
            .FirstOrDefaultAsync(u => u.Id == existingRecord.UserId);

        if (user == null)
        {
            return Unauthorized(new ProblemDetails
            {
                Status = StatusCodes.Status401Unauthorized,
                Title = "User not found",
                Detail = "The user associated with this token no longer exists."
            });
        }

        var roles = await PasswordAndRoleHelper.GetUserRolesAsync(_db, user);
        var patientId = user.PatientProfile?.Id;
        var newTokens = _jwtService.GenerateTokenPair(user, roles, patientId);

        _jwtService.RotateRefreshToken(tokenString, newTokens.RefreshToken);
        JwtTokenService.SetTokenCookies(Response, newTokens);

        return Ok(BuildAuthResponse(user, roles, patientId, newTokens));
    }

    /// <summary>
    /// Logs out the current user by revoking their Refresh Tokens, blacklisting the current Access Token JTI,
    /// and clearing authentication cookies.
    /// </summary>
    [HttpPost("logout")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public IActionResult Logout([FromBody] LogoutRequest? request)
    {
        var userId = PatientAccessService.GetUserId(User);
        if (!userId.HasValue)
        {
            return Unauthorized();
        }

        var refreshToken = request?.RefreshToken;
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            Request.Cookies.TryGetValue("refresh_token", out refreshToken);
        }

        var jti = User.FindFirst(JwtRegisteredClaimNames.Jti)?.Value;
        var revokedCount = _jwtService.RevokeUserTokens(userId.Value, refreshToken, jti);
        JwtTokenService.ClearTokenCookies(Response);

        return Ok(new
        {
            message = "Logged out successfully. Access and refresh tokens have been invalidated.",
            userId = userId.Value,
            revokedRefreshTokensCount = revokedCount,
            links = new List<LinkDto>
            {
                new("/api/auth/login", "login", "POST"),
                new("/api/auth/register", "register", "POST")
            }
        });
    }

    /// <summary>
    /// Returns the currently authenticated user's profile, derived roles, and decoded JWT claims.
    /// </summary>
    [HttpGet("me")]
    [Authorize]
    [ProducesResponseType(typeof(UserProfileDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<UserProfileDto>> GetCurrentUser()
    {
        var userId = PatientAccessService.GetUserId(User);
        if (!userId.HasValue)
            return Unauthorized();

        var user = await _db.Users
            .Include(u => u.PatientProfile)
            .FirstOrDefaultAsync(u => u.Id == userId.Value);

        if (user == null)
            return NotFound();

        var roles = await PasswordAndRoleHelper.GetUserRolesAsync(_db, user);
        var patientId = user.PatientProfile?.Id;

        var links = new List<LinkDto>
        {
            new("/api/auth/me", "self", "GET"),
            new("/api/auth/logout", "logout", "POST"),
            new("/api/auth/refresh", "refresh", "POST")
        };

        if (patientId.HasValue)
        {
            links.Add(new($"/api/patients/{patientId.Value}/dashboard", "patient-dashboard", "GET"));
        }

        return Ok(new UserProfileDto
        {
            Id = user.Id,
            UserName = user.UserName,
            Name = user.Name,
            Roles = roles,
            PatientId = patientId,
            Links = links
        });
    }

    /// <summary>
    /// Generates a TOTP secret key and otpauth:// URI for Google/Microsoft Authenticator setup.
    /// Call /api/auth/2fa/enable with a valid 6-digit code to activate 2FA.
    /// </summary>
    [HttpPost("2fa/setup")]
    [Authorize]
    [ProducesResponseType(typeof(TwoFactorSetupResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<TwoFactorSetupResponse>> SetupTwoFactor()
    {
        var userId = PatientAccessService.GetUserId(User);
        if (!userId.HasValue)
            return Unauthorized();

        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId.Value);
        if (user == null)
            return NotFound();

        var (secret, otpAuthUri) = _twoFactorService.BeginSetup(user.Id, user.UserName);

        return Ok(new TwoFactorSetupResponse
        {
            Secret = secret,
            OtpAuthUri = otpAuthUri,
            Message = "Add the secret or otpauth:// URI to Google/Microsoft Authenticator, then call POST /api/auth/2fa/enable with your 6-digit code.",
            Links =
            [
                new("/api/auth/2fa/enable", "enable-2fa", "POST"),
                new("/api/auth/me", "me", "GET")
            ]
        });
    }

    /// <summary>
    /// Confirms the 6-digit TOTP code and enables Two-Factor Authentication for the authenticated user.
    /// </summary>
    [HttpPost("2fa/enable")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public IActionResult EnableTwoFactor([FromBody] TwoFactorCodeRequest request)
    {
        var userId = PatientAccessService.GetUserId(User);
        if (!userId.HasValue)
            return Unauthorized();

        if (!_twoFactorService.Enable(userId.Value, request.Code))
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Invalid 2FA code or setup not started",
                Detail = "Call POST /api/auth/2fa/setup first and provide a valid 6-digit TOTP code."
            });
        }

        return Ok(new
        {
            message = "Two-factor authentication has been enabled for your account.",
            twoFactorEnabled = true,
            links = new List<LinkDto>
            {
                new("/api/auth/2fa/disable", "disable-2fa", "POST"),
                new("/api/auth/login", "login", "POST")
            }
        });
    }

    /// <summary>
    /// Disables Two-Factor Authentication for the authenticated user after verifying a valid 6-digit TOTP code.
    /// </summary>
    [HttpPost("2fa/disable")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public IActionResult DisableTwoFactor([FromBody] TwoFactorCodeRequest request)
    {
        var userId = PatientAccessService.GetUserId(User);
        if (!userId.HasValue)
            return Unauthorized();

        if (!_twoFactorService.Disable(userId.Value, request.Code))
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Invalid 2FA code or 2FA not enabled",
                Detail = "Two-factor authentication is not enabled or the provided 6-digit TOTP code is invalid."
            });
        }

        return Ok(new
        {
            message = "Two-factor authentication has been disabled for your account.",
            twoFactorEnabled = false
        });
    }

    /// <summary>
    /// Completes a 2FA-protected login by exchanging the twoFactorToken and 6-digit TOTP code for JWT Access and Refresh tokens.
    /// </summary>
    [HttpPost("2fa/verify")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(AuthResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<AuthResponse>> VerifyTwoFactor([FromBody] TwoFactorVerifyRequest request)
    {
        if (!_twoFactorService.VerifyLoginChallenge(request.TwoFactorToken, request.Code, out int userId))
        {
            return Unauthorized(new ProblemDetails
            {
                Status = StatusCodes.Status401Unauthorized,
                Title = "Invalid or expired 2FA verification",
                Detail = "The twoFactorToken has expired/already been used, or the 6-digit TOTP code is incorrect."
            });
        }

        var user = await _db.Users
            .Include(u => u.PatientProfile)
            .FirstOrDefaultAsync(u => u.Id == userId);

        if (user == null)
        {
            return Unauthorized(new ProblemDetails
            {
                Status = StatusCodes.Status401Unauthorized,
                Title = "User not found",
                Detail = "The user associated with this 2FA challenge no longer exists."
            });
        }

        var roles = await PasswordAndRoleHelper.GetUserRolesAsync(_db, user);
        var patientId = user.PatientProfile?.Id;
        var tokens = _jwtService.GenerateTokenPair(user, roles, patientId);

        JwtTokenService.SetTokenCookies(Response, tokens);

        return Ok(BuildAuthResponse(user, roles, patientId, tokens));
    }

    private static AuthResponse BuildAuthResponse(
        UserEntity user,
        List<string> roles,
        int? patientId,
        TokenPairResult tokens)
    {
        var userLinks = new List<LinkDto>
        {
            new("/api/auth/me", "self", "GET"),
            new("/api/auth/refresh", "refresh", "POST"),
            new("/api/auth/logout", "logout", "POST")
        };

        if (patientId.HasValue)
        {
            userLinks.Add(new($"/api/patients/{patientId.Value}", "patient-profile", "GET"));
            userLinks.Add(new($"/api/patients/{patientId.Value}/dashboard", "patient-dashboard", "GET"));
        }

        return new AuthResponse
        {
            AccessToken = tokens.AccessToken,
            AccessTokenExpiresAtUtc = tokens.AccessTokenExpiresAtUtc,
            RefreshToken = tokens.RefreshToken,
            RefreshTokenExpiresAtUtc = tokens.RefreshTokenExpiresAtUtc,
            TokenType = tokens.TokenType,
            User = new UserProfileDto
            {
                Id = user.Id,
                UserName = user.UserName,
                Name = user.Name,
                Roles = roles,
                PatientId = patientId,
                Links = userLinks
            },
            Links = userLinks
        };
    }
}
