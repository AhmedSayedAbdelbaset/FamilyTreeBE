using System.Text;

namespace FamilyTree.Domain;

/// <summary>
/// Arabic-aware name normalization so that spelling variants match:
/// "عبد الباسط" = "عبدالباسط", "أحمد" = "احمد", "فاطمة" = "فاطمه", "مصطفى" = "مصطفي".
/// </summary>
public static class NameNormalizer
{
    /// <summary>Trims and collapses inner whitespace; used for the value we display.</summary>
    public static string Clean(string? value) =>
        string.Join(' ', (value ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>Key used for comparisons and lookups.</summary>
    public static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;

        var sb = new StringBuilder(value.Length);
        foreach (var ch in value)
        {
            if (char.IsWhiteSpace(ch) || ch == '\u0640') continue;                 // spaces, tatweel
            if (ch is >= '\u064B' and <= '\u065F' || ch == '\u0670') continue;    // harakat

            sb.Append(ch switch
            {
                'أ' or 'إ' or 'آ' or 'ٱ' => 'ا',
                'ة' => 'ه',
                'ى' => 'ي',
                'ؤ' => 'و',
                'ئ' => 'ي',
                _ => char.ToLowerInvariant(ch),
            });
        }
        return sb.ToString();
    }
}
