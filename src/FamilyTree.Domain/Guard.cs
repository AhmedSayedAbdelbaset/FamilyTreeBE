using System.Net.Mail;
using System.Text;

namespace FamilyTree.Domain;

public static class Guard
{
    public const int EmailMaxLength = 200;
    public const int PhoneMaxLength = 20;

    public static string Text(string? value, int maxLength, string fieldName)
    {
        var cleaned = NameNormalizer.Clean(value);
        if (cleaned.Length == 0) throw new DomainException($"{fieldName} مطلوب.");
        if (cleaned.Length > maxLength) throw new DomainException($"{fieldName} لازم يكون {maxLength} حرف أو أقل.");
        return cleaned;
    }

    /// <summary>Optional free text (e.g. a job): trimmed, null when empty.</summary>
    public static string? OptionalText(string? value, int maxLength, string fieldName)
    {
        var cleaned = NameNormalizer.Clean(value);
        if (cleaned.Length == 0) return null;
        if (cleaned.Length > maxLength) throw new DomainException($"{fieldName} لازم يكون {maxLength} حرف أو أقل.");
        return cleaned;
    }

    /// <summary>A valid e-mail address, trimmed and lower-cased.</summary>
    public static string Email(string? value, string fieldName = "الإيميل")
    {
        var trimmed = (value ?? string.Empty).Trim();
        if (trimmed.Length == 0) throw new DomainException($"{fieldName} مطلوب.");
        if (trimmed.Length > EmailMaxLength || !MailAddress.TryCreate(trimmed, out var address) || address.Address != trimmed)
            throw new DomainException($"{fieldName} مش مكتوب صح.");
        return trimmed.ToLowerInvariant();
    }

    /// <summary>
    /// Optional phone number: Arabic digits become Latin, spaces and dashes are dropped.
    /// Returns null when empty.
    /// </summary>
    public static string? Phone(string? value, string fieldName = "رقم التليفون")
    {
        if (string.IsNullOrWhiteSpace(value)) return null;

        var sb = new StringBuilder();
        foreach (var ch in value.Trim())
        {
            if (ch is >= '٠' and <= '٩') sb.Append((char)('0' + (ch - '٠')));
            else if (ch is >= '۰' and <= '۹') sb.Append((char)('0' + (ch - '۰')));
            else if (char.IsAsciiDigit(ch)) sb.Append(ch);
            else if (ch == '+' && sb.Length == 0) sb.Append(ch);
            else if (ch is ' ' or '-' or '(' or ')') continue;
            else throw new DomainException($"{fieldName} لازم يكون أرقام بس.");
        }

        var digits = sb.ToString().TrimStart('+').Length;
        if (digits is < 7 or > 15) throw new DomainException($"{fieldName} مش مكتوب صح.");
        return sb.ToString();
    }

    /// <summary>Same as <see cref="Phone"/> but the value is required.</summary>
    public static string RequiredPhone(string? value, string fieldName = "رقم التليفون") =>
        Phone(value, fieldName) ?? throw new DomainException($"{fieldName} مطلوب.");
}
