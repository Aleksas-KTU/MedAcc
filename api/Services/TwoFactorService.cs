using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;

namespace Api.Services;

/// <summary>
/// Pure .NET RFC 6238 TOTP Two-Factor Authentication service (compatible with Google & Microsoft Authenticator).
/// Stores per-user 2FA secrets and short-lived login challenges in memory so agents/db.sql remains unmodified.
/// </summary>
public class TwoFactorService
{
    private const string Base32Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
    private const string Issuer = "SaitynaiMedicalTracker";
    private const int TimeStepSeconds = 30;
    private const int ChallengeLifetimeMinutes = 5;

    private readonly ConcurrentDictionary<int, string> _pendingSecrets = new();
    private readonly ConcurrentDictionary<int, string> _enabledSecrets = new();
    private readonly ConcurrentDictionary<string, (int UserId, DateTime ExpiresAtUtc)> _loginChallenges = new();

    public bool IsEnabled(int userId) => _enabledSecrets.ContainsKey(userId);

    public (string Secret, string OtpAuthUri) BeginSetup(int userId, string userName)
    {
        byte[] secretBytes = RandomNumberGenerator.GetBytes(20);
        string base32Secret = Base32Encode(secretBytes);
        _pendingSecrets[userId] = base32Secret;

        string label = $"{Uri.EscapeDataString(Issuer)}:{Uri.EscapeDataString(userName)}";
        string otpAuthUri =
            $"otpauth://totp/{label}?secret={base32Secret}&issuer={Uri.EscapeDataString(Issuer)}&digits=6&period={TimeStepSeconds}";

        return (base32Secret, otpAuthUri);
    }

    public bool Enable(int userId, string code)
    {
        if (!_pendingSecrets.TryGetValue(userId, out var pendingSecret))
            return false;

        if (!VerifyCode(pendingSecret, code))
            return false;

        _enabledSecrets[userId] = pendingSecret;
        _pendingSecrets.TryRemove(userId, out _);
        return true;
    }

    public bool Disable(int userId, string code)
    {
        if (!_enabledSecrets.TryGetValue(userId, out var enabledSecret))
            return false;

        if (!VerifyCode(enabledSecret, code))
            return false;

        _enabledSecrets.TryRemove(userId, out _);
        return true;
    }

    public (string TwoFactorToken, DateTime ExpiresAtUtc) CreateLoginChallenge(int userId)
    {
        byte[] tokenBytes = RandomNumberGenerator.GetBytes(32);
        string token = Convert.ToBase64String(tokenBytes)
            .Replace("+", "-")
            .Replace("/", "_")
            .TrimEnd('=');

        var expiresAtUtc = DateTime.UtcNow.AddMinutes(ChallengeLifetimeMinutes);
        _loginChallenges[token] = (userId, expiresAtUtc);
        return (token, expiresAtUtc);
    }

    public bool VerifyLoginChallenge(string twoFactorToken, string code, out int userId)
    {
        userId = 0;
        if (string.IsNullOrWhiteSpace(twoFactorToken))
            return false;

        if (!_loginChallenges.TryGetValue(twoFactorToken, out var challenge))
            return false;

        if (DateTime.UtcNow > challenge.ExpiresAtUtc)
        {
            _loginChallenges.TryRemove(twoFactorToken, out _);
            return false;
        }

        if (!_enabledSecrets.TryGetValue(challenge.UserId, out var secret))
            return false;

        if (!VerifyCode(secret, code))
            return false;

        _loginChallenges.TryRemove(twoFactorToken, out _);
        userId = challenge.UserId;
        return true;
    }

    public static bool VerifyCode(string base32Secret, string code)
    {
        if (string.IsNullOrWhiteSpace(code))
            return false;

        string normalizedCode = code.Replace(" ", "").Trim();
        if (normalizedCode.Length != 6 || !normalizedCode.All(char.IsDigit))
            return false;

        byte[] normalizedBytes = Encoding.ASCII.GetBytes(normalizedCode);
        DateTime utcNow = DateTime.UtcNow;

        // Allow +/- 1 time step (30s) to tolerate minor clock drift
        for (int stepOffset = -1; stepOffset <= 1; stepOffset++)
        {
            string expected = GenerateCode(base32Secret, utcNow.AddSeconds(stepOffset * TimeStepSeconds));
            byte[] expectedBytes = Encoding.ASCII.GetBytes(expected);
            if (CryptographicOperations.FixedTimeEquals(normalizedBytes, expectedBytes))
            {
                return true;
            }
        }

        return false;
    }

    public static string GenerateCode(string base32Secret, DateTime utcNow)
    {
        byte[] keyBytes = Base32Decode(base32Secret);
        long counter = new DateTimeOffset(utcNow).ToUnixTimeSeconds() / TimeStepSeconds;

        Span<byte> counterBytes = stackalloc byte[8];
        BinaryPrimitives.WriteInt64BigEndian(counterBytes, counter);

        using var hmac = new HMACSHA1(keyBytes);
        byte[] hash = hmac.ComputeHash(counterBytes.ToArray());

        int offset = hash[^1] & 0x0F;
        int binaryCode =
            ((hash[offset] & 0x7F) << 24) |
            ((hash[offset + 1] & 0xFF) << 16) |
            ((hash[offset + 2] & 0xFF) << 8) |
            (hash[offset + 3] & 0xFF);

        int otp = binaryCode % 1_000_000;
        return otp.ToString("D6");
    }

    private static string Base32Encode(byte[] data)
    {
        if (data.Length == 0)
            return string.Empty;

        var result = new StringBuilder((data.Length * 8 + 4) / 5);
        int buffer = 0;
        int bitsLeft = 0;

        foreach (byte b in data)
        {
            buffer = (buffer << 8) | b;
            bitsLeft += 8;
            while (bitsLeft >= 5)
            {
                int index = (buffer >> (bitsLeft - 5)) & 0x1F;
                result.Append(Base32Alphabet[index]);
                bitsLeft -= 5;
            }
        }

        if (bitsLeft > 0)
        {
            int index = (buffer << (5 - bitsLeft)) & 0x1F;
            result.Append(Base32Alphabet[index]);
        }

        return result.ToString();
    }

    private static byte[] Base32Decode(string base32)
    {
        string clean = base32.Trim().Replace(" ", "").Replace("=", "").ToUpperInvariant();
        if (clean.Length == 0)
            return [];

        var output = new List<byte>(clean.Length * 5 / 8);
        int buffer = 0;
        int bitsLeft = 0;

        foreach (char c in clean)
        {
            int val = Base32Alphabet.IndexOf(c);
            if (val < 0)
                throw new FormatException($"Invalid Base32 character '{c}'.");

            buffer = (buffer << 5) | val;
            bitsLeft += 5;
            if (bitsLeft >= 8)
            {
                output.Add((byte)((buffer >> (bitsLeft - 8)) & 0xFF));
                bitsLeft -= 8;
            }
        }

        return output.ToArray();
    }
}
