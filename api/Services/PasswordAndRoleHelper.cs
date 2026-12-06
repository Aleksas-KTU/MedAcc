using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Api.Services;

public static partial class PasswordAndRoleHelper
{
    private const int SaltSize = 16;
    private const int KeySize = 32;
    private const int Iterations = 100_000;

    public static string HashPasswordWithRole(string plainPassword, string primaryRole)
    {
        var normalizedRole = NormalizeRole(primaryRole);
        byte[] salt = RandomNumberGenerator.GetBytes(SaltSize);
        byte[] hash = Rfc2898DeriveBytes.Pbkdf2(
            plainPassword,
            salt,
            Iterations,
            HashAlgorithmName.SHA256,
            KeySize);

        return $"{normalizedRole}${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
    }

    public static bool VerifyPassword(string plainPassword, string storedPassword)
    {
        if (string.IsNullOrEmpty(storedPassword))
            return false;

        var parts = storedPassword.Split('$');
        if (parts.Length == 3)
        {
            try
            {
                byte[] salt = Convert.FromBase64String(parts[1]);
                byte[] expectedHash = Convert.FromBase64String(parts[2]);
                byte[] actualHash = Rfc2898DeriveBytes.Pbkdf2(
                    plainPassword,
                    salt,
                    Iterations,
                    HashAlgorithmName.SHA256,
                    KeySize);

                return CryptographicOperations.FixedTimeEquals(actualHash, expectedHash);
            }
            catch
            {
                return false;
            }
        }

        // Fallback if a raw/plain password was manually inserted into DB
        return storedPassword == plainPassword;
    }

    public static string? ExtractStoredRole(string storedPassword)
    {
        if (string.IsNullOrEmpty(storedPassword))
            return null;

        var parts = storedPassword.Split('$');
        if (parts.Length == 3 && AppRoles.All.Contains(parts[0], StringComparer.OrdinalIgnoreCase))
        {
            return NormalizeRole(parts[0]);
        }

        return null;
    }

    public static string UpdateStoredRole(string storedPassword, string newPrimaryRole)
    {
        var normalizedRole = NormalizeRole(newPrimaryRole);
        var parts = storedPassword.Split('$');
        if (parts.Length == 3)
        {
            return $"{normalizedRole}${parts[1]}${parts[2]}";
        }

        return HashPasswordWithRole(storedPassword, normalizedRole);
    }

    public static string NormalizeRole(string? role)
    {
        if (string.IsNullOrWhiteSpace(role))
            return AppRoles.Patient;

        foreach (var valid in AppRoles.All)
        {
            if (string.Equals(valid, role.Trim(), StringComparison.OrdinalIgnoreCase))
                return valid;
        }

        return AppRoles.Patient;
    }

    public static async Task<List<string>> GetUserRolesAsync(AppDbContext db, UserEntity user)
    {
        var roles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var storedRole = ExtractStoredRole(user.Password);
        if (!string.IsNullOrEmpty(storedRole))
        {
            roles.Add(storedRole);
        }

        bool isPatient = await db.Patients.AnyAsync(p => p.UserId == user.Id);
        if (isPatient)
            roles.Add(AppRoles.Patient);

        // Doctor and Admin roles are assigned strictly by an Admin (storedRole),
        // never implicitly granted by stray Patient_Doctors rows.

        bool isBuddy = await db.PatientBuddies.AnyAsync(pb => pb.BuddyId == user.Id);
        if (isBuddy)
            roles.Add(AppRoles.Buddy);

        if (roles.Count == 0)
        {
            roles.Add(AppRoles.Patient);
        }

        return roles.ToList();
    }

    // Comment Author metadata encoding inside "Comment"."TextComent" so db.sql schema remains 100% untouched
    [GeneratedRegex(@"^\[uid:(?<uid>\d+)\|(?<uname>[^\]]+)\]\s*(?<text>.*)$", RegexOptions.Singleline)]
    private static partial Regex CommentAuthorRegex();

    public static string FormatCommentWithAuthor(int authorUserId, string authorName, string cleanText)
    {
        var safeName = authorName.Replace("]", "").Replace("|", " ").Trim();
        return $"[uid:{authorUserId}|{safeName}] {cleanText.Trim()}";
    }

    public static (int? AuthorUserId, string? AuthorName, string CleanText) ParseComment(string rawTextComent)
    {
        if (string.IsNullOrEmpty(rawTextComent))
            return (null, null, string.Empty);

        var match = CommentAuthorRegex().Match(rawTextComent);
        if (match.Success && int.TryParse(match.Groups["uid"].Value, out int uid))
        {
            return (uid, match.Groups["uname"].Value, match.Groups["text"].Value);
        }

        return (null, null, rawTextComent);
    }
}
