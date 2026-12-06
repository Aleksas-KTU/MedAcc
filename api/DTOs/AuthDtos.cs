using System.ComponentModel.DataAnnotations;

namespace Api.DTOs;

public class RegisterRequest
{
    [Required(ErrorMessage = "UserName is required.")]
    [StringLength(255, MinimumLength = 3, ErrorMessage = "UserName must be between 3 and 255 characters.")]
    public string UserName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Password is required.")]
    [StringLength(100, MinimumLength = 6, ErrorMessage = "Password must be between 6 and 100 characters.")]
    public string Password { get; set; } = string.Empty;

    [Required(ErrorMessage = "Name is required.")]
    [StringLength(255, MinimumLength = 2, ErrorMessage = "Name must be between 2 and 255 characters.")]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Self-registrable role: "Patient" (default) or "Buddy".
    /// Privileged roles ("Doctor", "Admin") cannot be self-registered and must be assigned by an Admin.
    /// </summary>
    public string Role { get; set; } = "Patient";

    // Optional Patient profile fields if Role == "Patient"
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

public class LoginRequest
{
    [Required(ErrorMessage = "UserName is required.")]
    public string UserName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Password is required.")]
    public string Password { get; set; } = string.Empty;
}

public class RefreshTokenRequest
{
    public string? RefreshToken { get; set; }
}

public class LogoutRequest
{
    public string? RefreshToken { get; set; }
}

public class UserProfileDto
{
    public int Id { get; set; }
    public string UserName { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public List<string> Roles { get; set; } = new();
    public int? PatientId { get; set; }
    public List<LinkDto> Links { get; set; } = new();
}

public class AuthResponse
{
    public string AccessToken { get; set; } = string.Empty;
    public DateTime AccessTokenExpiresAtUtc { get; set; }
    public string RefreshToken { get; set; } = string.Empty;
    public DateTime RefreshTokenExpiresAtUtc { get; set; }
    public string TokenType { get; set; } = "Bearer";
    public UserProfileDto User { get; set; } = null!;
    public List<LinkDto> Links { get; set; } = new();
}

public class TwoFactorSetupResponse
{
    public string Secret { get; set; } = string.Empty;
    public string OtpAuthUri { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public List<LinkDto> Links { get; set; } = new();
}

public class TwoFactorCodeRequest
{
    [Required(ErrorMessage = "Code is required.")]
    [RegularExpression(@"^\d{6}$", ErrorMessage = "Code must be a 6-digit TOTP code.")]
    public string Code { get; set; } = string.Empty;
}

public class TwoFactorVerifyRequest
{
    [Required(ErrorMessage = "TwoFactorToken is required.")]
    public string TwoFactorToken { get; set; } = string.Empty;

    [Required(ErrorMessage = "Code is required.")]
    [RegularExpression(@"^\d{6}$", ErrorMessage = "Code must be a 6-digit TOTP code.")]
    public string Code { get; set; } = string.Empty;
}

public class TwoFactorChallengeResponse
{
    public bool RequiresTwoFactor { get; set; } = true;
    public string TwoFactorToken { get; set; } = string.Empty;
    public DateTime ExpiresAtUtc { get; set; }
    public string Message { get; set; } = string.Empty;
    public List<LinkDto> Links { get; set; } = new();
}

public class AssignRoleRequest
{
    [Required(ErrorMessage = "Role is required.")]
    public string Role { get; set; } = string.Empty;
}

public class AdminUserSummaryDto
{
    public int Id { get; set; }
    public string UserName { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public List<string> Roles { get; set; } = new();
    public int? PatientId { get; set; }
    public List<LinkDto> Links { get; set; } = new();
}
