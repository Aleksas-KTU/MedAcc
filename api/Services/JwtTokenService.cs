using System.Collections.Concurrent;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Api.Models;
using Microsoft.IdentityModel.Tokens;

namespace Api.Services;

public class RefreshTokenRecord
{
    public string Token { get; set; } = string.Empty;
    public int UserId { get; set; }
    public string UserName { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
    public bool IsRevoked { get; set; }
    public DateTime? RevokedAtUtc { get; set; }
    public string? ReplacedByToken { get; set; }

    public bool IsActive => !IsRevoked && DateTime.UtcNow < ExpiresAtUtc;
}

public class TokenPairResult
{
    public string AccessToken { get; set; } = string.Empty;
    public DateTime AccessTokenExpiresAtUtc { get; set; }
    public string RefreshToken { get; set; } = string.Empty;
    public DateTime RefreshTokenExpiresAtUtc { get; set; }
    public string TokenType { get; set; } = "Bearer";
}

/// <summary>
/// Manages JWT Access Token creation, HMAC-SHA256 signing, Refresh Token rotation,
/// and immediate token revocation on logout.
/// </summary>
public class JwtTokenService
{
    private readonly IConfiguration _configuration;

    // Server-side store for Refresh Tokens, revoked Access Token JTIs, and per-user session invalidation timestamps
    private static readonly ConcurrentDictionary<string, RefreshTokenRecord> RefreshTokens = new();
    private static readonly ConcurrentDictionary<string, DateTime> RevokedAccessTokenJtis = new();
    private static readonly ConcurrentDictionary<int, DateTime> UserTokensInvalidatedBeforeUtc = new();
    private static readonly ConcurrentDictionary<int, ConcurrentDictionary<string, DateTime>> UserIssuedJtis = new();

    public JwtTokenService(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    public string GetSecretKey() =>
        _configuration["Jwt:Key"] ?? "Saitynai_Medical_Tracker_Super_Secret_Signing_Key_2026_KTU_T120B165!";

    public string GetIssuer() =>
        _configuration["Jwt:Issuer"] ?? "SaitynaiMedicalApi";

    public string GetAudience() =>
        _configuration["Jwt:Audience"] ?? "SaitynaiMedicalClient";

    public int GetAccessTokenMinutes() =>
        int.TryParse(_configuration["Jwt:AccessTokenMinutes"], out int mins) ? mins : 15;

    public int GetRefreshTokenDays() =>
        int.TryParse(_configuration["Jwt:RefreshTokenDays"], out int days) ? days : 7;

    /// <summary>
    /// Creates a short-lived signed JWT Access Token and a long-lived Refresh Token.
    /// JWT Structure: Header.Payload.Signature
    /// - Header: {"alg": "HS256", "typ": "JWT"}
    /// - Payload (Claims): sub (User ID), unique_name (User_name), name (Full Name), role (Patient/Doctor/Buddy/Admin), jti, iat, exp
    /// - Signature: HMAC-SHA256 signature computed using symmetric secret key from configuration.
    /// </summary>
    public TokenPairResult GenerateTokenPair(UserEntity user, IEnumerable<string> roles, int? patientId = null)
    {
        var now = DateTime.UtcNow;
        var accessExpires = now.AddMinutes(GetAccessTokenMinutes());
        var refreshExpires = now.AddDays(GetRefreshTokenDays());
        var jti = Guid.NewGuid().ToString("N");

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(JwtRegisteredClaimNames.UniqueName, user.UserName),
            new("name", user.Name),
            new(JwtRegisteredClaimNames.Jti, jti),
            new(JwtRegisteredClaimNames.Iat, new DateTimeOffset(now).ToUnixTimeSeconds().ToString(), ClaimValueTypes.Integer64)
        };

        if (patientId.HasValue)
        {
            claims.Add(new Claim("patient_id", patientId.Value.ToString()));
        }

        foreach (var role in roles.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            claims.Add(new Claim("role", role));
        }

        // Sign the JWT using HMAC-SHA256 and the secret key from appsettings.json / environment variables
        var keyBytes = Encoding.UTF8.GetBytes(GetSecretKey());
        var securityKey = new SymmetricSecurityKey(keyBytes);
        var signingCredentials = new SigningCredentials(securityKey, SecurityAlgorithms.HmacSha256);

        var jwtToken = new JwtSecurityToken(
            issuer: GetIssuer(),
            audience: GetAudience(),
            claims: claims,
            notBefore: now,
            expires: accessExpires,
            signingCredentials: signingCredentials);

        var accessTokenString = new JwtSecurityTokenHandler().WriteToken(jwtToken);

        var userJtis = UserIssuedJtis.GetOrAdd(user.Id, _ => new ConcurrentDictionary<string, DateTime>());
        userJtis[jti] = now;

        // Generate a cryptographically secure long-lived Refresh Token
        var refreshTokenString = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
        var refreshRecord = new RefreshTokenRecord
        {
            Token = refreshTokenString,
            UserId = user.Id,
            UserName = user.UserName,
            CreatedAtUtc = now,
            ExpiresAtUtc = refreshExpires,
            IsRevoked = false
        };

        RefreshTokens[refreshTokenString] = refreshRecord;

        return new TokenPairResult
        {
            AccessToken = accessTokenString,
            AccessTokenExpiresAtUtc = accessExpires,
            RefreshToken = refreshTokenString,
            RefreshTokenExpiresAtUtc = refreshExpires,
            TokenType = "Bearer"
        };
    }

    public RefreshTokenRecord? GetRefreshToken(string token)
    {
        if (string.IsNullOrWhiteSpace(token))
            return null;

        return RefreshTokens.TryGetValue(token, out var record) ? record : null;
    }

    public void RotateRefreshToken(string oldToken, string newToken)
    {
        if (RefreshTokens.TryGetValue(oldToken, out var record))
        {
            record.IsRevoked = true;
            record.RevokedAtUtc = DateTime.UtcNow;
            record.ReplacedByToken = newToken;
        }
    }

    /// <summary>
    /// Marks all refresh tokens for a user (or a specific refresh token) as revoked,
    /// and blacklists the current Access Token's JTI so it cannot be reused after logout.
    /// </summary>
    public int RevokeUserTokens(int userId, string? specificRefreshToken = null, string? accessTokenJti = null)
    {
        int revokedCount = 0;
        var now = DateTime.UtcNow;

        if (!string.IsNullOrWhiteSpace(accessTokenJti))
        {
            RevokedAccessTokenJtis[accessTokenJti] = now.AddMinutes(GetAccessTokenMinutes() + 5);
        }

        if (!string.IsNullOrWhiteSpace(specificRefreshToken) &&
            RefreshTokens.TryGetValue(specificRefreshToken, out var singleRecord))
        {
            if (!singleRecord.IsRevoked)
            {
                singleRecord.IsRevoked = true;
                singleRecord.RevokedAtUtc = now;
                revokedCount++;
            }
        }

        foreach (var kvp in RefreshTokens)
        {
            if (kvp.Value.UserId == userId && !kvp.Value.IsRevoked)
            {
                kvp.Value.IsRevoked = true;
                kvp.Value.RevokedAtUtc = now;
                revokedCount++;
            }
        }

        return revokedCount;
    }

    public bool IsAccessTokenJtiRevoked(string? jti)
    {
        if (string.IsNullOrWhiteSpace(jti))
            return false;

        return RevokedAccessTokenJtis.ContainsKey(jti);
    }

    /// <summary>
    /// Invalidates all active access and refresh tokens for a user (used when Admin changes roles or revokes access).
    /// </summary>
    public void InvalidateAllUserSessions(int userId)
    {
        var now = DateTime.UtcNow;
        UserTokensInvalidatedBeforeUtc[userId] = now;

        if (UserIssuedJtis.TryGetValue(userId, out var userJtis))
        {
            var expiryMarker = now.AddMinutes(GetAccessTokenMinutes() + 5);
            foreach (var kvp in userJtis)
            {
                if (kvp.Value <= now)
                {
                    RevokedAccessTokenJtis[kvp.Key] = expiryMarker;
                }
            }
        }

        RevokeUserTokens(userId);
    }

    public bool IsAccessTokenIssuedBeforeInvalidation(int userId, DateTime issuedAtUtc, string? jti = null)
    {
        if (!UserTokensInvalidatedBeforeUtc.TryGetValue(userId, out var invalidatedBeforeUtc))
            return false;

        if (!string.IsNullOrWhiteSpace(jti) &&
            UserIssuedJtis.TryGetValue(userId, out var userJtis) &&
            userJtis.TryGetValue(jti, out var exactIssuedAtUtc))
        {
            return exactIssuedAtUtc <= invalidatedBeforeUtc;
        }

        return issuedAtUtc < invalidatedBeforeUtc;
    }

    /// <summary>
    /// Attaches Access and Refresh tokens as HttpOnly + Secure cookies in addition to the JSON response body.
    /// </summary>
    public static void SetTokenCookies(HttpResponse response, TokenPairResult tokens)
    {
        bool isHttps = response.HttpContext.Request.IsHttps;

        var accessCookieOptions = new CookieOptions
        {
            HttpOnly = true,
            Secure = isHttps,
            SameSite = SameSiteMode.Lax,
            Expires = tokens.AccessTokenExpiresAtUtc,
            Path = "/"
        };

        var refreshCookieOptions = new CookieOptions
        {
            HttpOnly = true,
            Secure = isHttps,
            SameSite = SameSiteMode.Lax,
            Expires = tokens.RefreshTokenExpiresAtUtc,
            Path = "/api/auth"
        };

        response.Cookies.Append("access_token", tokens.AccessToken, accessCookieOptions);
        response.Cookies.Append("refresh_token", tokens.RefreshToken, refreshCookieOptions);
    }

    public static void ClearTokenCookies(HttpResponse response)
    {
        bool isHttps = response.HttpContext.Request.IsHttps;

        var clearOptions = new CookieOptions
        {
            HttpOnly = true,
            Secure = isHttps,
            SameSite = SameSiteMode.Lax,
            Path = "/"
        };

        response.Cookies.Delete("access_token", clearOptions);
        response.Cookies.Delete("refresh_token", new CookieOptions
        {
            HttpOnly = true,
            Secure = isHttps,
            SameSite = SameSiteMode.Lax,
            Path = "/api/auth"
        });
    }
}
