using System.Security.Cryptography;
using System.Text;
using FamilyTree.Domain;

namespace FamilyTree.Application.Access;

/// <summary>Generates, normalizes and hashes the secret codes of trees and branch managers.</summary>
public static class SecretCodes
{
    public const int MinLength = 6;
    public const int MaxLength = 32;

    // No 0/O, 1/I/L: easy to read out over the phone.
    private const string Alphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
    private const int Iterations = 100_000;

    /// <summary>A random code like "K7M2-QX9P".</summary>
    public static string Generate()
    {
        Span<char> chars = stackalloc char[8];
        for (var i = 0; i < chars.Length; i++) chars[i] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];
        return $"{chars[..4]}-{chars[4..]}";
    }

    /// <summary>Upper-case, without spaces or dashes: "k7m2 qx9p" = "K7M2-QX9P".</summary>
    public static string Normalize(string? code)
    {
        var sb = new StringBuilder();
        foreach (var ch in code ?? string.Empty)
        {
            if (char.IsWhiteSpace(ch) || ch == '-') continue;
            if (ch is >= '٠' and <= '٩') sb.Append((char)('0' + (ch - '٠')));
            else sb.Append(char.ToUpperInvariant(ch));
        }
        return sb.ToString();
    }

    /// <summary>Checks a code the owner chose himself.</summary>
    public static string Validate(string? code)
    {
        var normalized = Normalize(code);
        if (normalized.Length < MinLength) throw new DomainException($"الكود لازم يكون {MinLength} حروف أو أرقام على الأقل.");
        if (normalized.Length > MaxLength) throw new DomainException($"الكود لازم يكون {MaxLength} حرف أو أقل.");
        return normalized;
    }

    public static string Hash(string code)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(Normalize(code), salt, Iterations, HashAlgorithmName.SHA256, 32);
        return $"v1.{Iterations}.{Convert.ToBase64String(salt)}.{Convert.ToBase64String(hash)}";
    }

    public static bool Verify(string? code, string? stored)
    {
        if (string.IsNullOrEmpty(stored)) return false;
        var parts = stored.Split('.');
        if (parts.Length != 4 || parts[0] != "v1" || !int.TryParse(parts[1], out var iterations)) return false;

        var salt = Convert.FromBase64String(parts[2]);
        var expected = Convert.FromBase64String(parts[3]);
        var actual = Rfc2898DeriveBytes.Pbkdf2(Normalize(code), salt, iterations, HashAlgorithmName.SHA256, expected.Length);
        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }
}
