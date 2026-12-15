namespace FamilyTree.Application.Services;

/// <summary>Builds "أحمد سيد محمود عبد الباسط" by walking up the fathers.</summary>
internal static class Lineage
{
    public const int FullNameParts = 5;

    public sealed record Node(Guid Id, Guid? FatherId, string Name);

    public static string FullName(Guid id, IReadOnlyDictionary<Guid, Node> nodes)
    {
        var parts = new List<string>(FullNameParts);
        var current = nodes.GetValueOrDefault(id);
        while (current is not null && parts.Count < FullNameParts)
        {
            parts.Add(current.Name);
            current = current.FatherId is { } father ? nodes.GetValueOrDefault(father) : null;
        }
        return string.Join(' ', parts);
    }

    /// <summary>True when <paramref name="ancestorId"/> is <paramref name="personId"/> himself or one of his fathers.</summary>
    public static bool IsSelfOrDescendantOf(Guid personId, Guid ancestorId, IReadOnlyDictionary<Guid, Node> nodes)
    {
        Guid? current = personId;
        var guard = 0;
        while (current is { } id && guard++ < 10_000)
        {
            if (id == ancestorId) return true;
            current = nodes.GetValueOrDefault(id)?.FatherId;
        }
        return false;
    }
}
