namespace FamilyTree.Domain;

internal static class Guard
{
    public static string Text(string? value, int maxLength, string fieldName)
    {
        var cleaned = NameNormalizer.Clean(value);
        if (cleaned.Length == 0) throw new DomainException($"{fieldName} مطلوب.");
        if (cleaned.Length > maxLength) throw new DomainException($"{fieldName} لازم يكون {maxLength} حرف أو أقل.");
        return cleaned;
    }
}
