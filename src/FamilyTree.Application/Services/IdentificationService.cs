using FamilyTree.Application.Abstractions;
using FamilyTree.Application.Contracts;
using FamilyTree.Domain;
using Microsoft.EntityFrameworkCore;

namespace FamilyTree.Application.Services;

/// <summary>
/// Finds a person from his four-part name ("أحمد سيد محمود عبد الباسط") inside a family.
/// </summary>
public class IdentificationService(IFamilyTreeDbContext db)
{
    private const int FullNameParts = 5;

    private sealed record Node(Guid Id, Guid? FatherId, string Name, string NormalizedName);

    public async Task<IdentifyResult> IdentifyAsync(IdentifyRequest request, CancellationToken ct)
    {
        // chain[0] = the person, chain[1] = father, chain[2] = grandfather, chain[3] = great-grandfather
        string[] names =
        [
            NameNormalizer.Clean(request.FirstName),
            NameNormalizer.Clean(request.FatherName),
            NameNormalizer.Clean(request.GrandfatherName),
            NameNormalizer.Clean(request.GreatGrandfatherName),
        ];
        if (names.Any(n => n.Length == 0)) throw new DomainException("لازم تكتب اسمك رباعي.");
        var chain = names.Select(NameNormalizer.Normalize).ToArray();

        var familyOrResult = await ResolveFamilyAsync(request, ct);
        if (familyOrResult.Result is not null) return familyOrResult.Result;
        var family = familyOrResult.Family!;

        var nodes = await db.Persons.AsNoTracking()
            .Where(p => p.FamilyId == family.Id)
            .Select(p => new Node(p.Id, p.FatherId, p.Name, p.NormalizedName))
            .ToDictionaryAsync(p => p.Id, ct);

        // Try the person himself first, then the closest ancestor that exists.
        for (var level = 0; level < chain.Length; level++)
        {
            var matches = nodes.Values
                .Where(n => n.NormalizedName == chain[level] && AncestorsMatch(n, chain, level, nodes))
                .Select(n => new PersonMatchDto(n.Id, FullName(n, nodes)))
                .OrderBy(m => m.FullName)
                .ToList();

            if (matches.Count == 0) continue;

            if (level == 0) return IdentifyResult.Of(IdentifyStatus.Found, family, persons: matches);

            // names below the matched ancestor, top-down: e.g. [سيد, أحمد] under محمود
            var missing = names.Take(level).Reverse().ToList();
            return IdentifyResult.Of(IdentifyStatus.PartialMatch, family, persons: matches, missingNames: missing);
        }

        return IdentifyResult.Of(IdentifyStatus.NoMatch, family);
    }

    private async Task<(FamilyDto? Family, IdentifyResult? Result)> ResolveFamilyAsync(IdentifyRequest request, CancellationToken ct)
    {
        if (request.FamilyId is { } familyId)
            return (await db.GetDtoAsync(familyId, ct), null);

        var name = NameNormalizer.Normalize(request.FamilyName);
        if (name.Length == 0) throw new DomainException("اسم العائلة مطلوب.");
        var location = NameNormalizer.Normalize(request.Location);

        var query = db.Families.AsNoTracking().Where(f => f.NormalizedName == name);
        if (location.Length > 0) query = query.Where(f => f.NormalizedLocation == location);
        var families = await query.OrderBy(f => f.Location).SelectDto().ToListAsync(ct);

        return families.Count switch
        {
            0 => (null, IdentifyResult.Of(IdentifyStatus.FamilyNotFound)),
            1 => (families[0], null),
            _ => (null, IdentifyResult.Of(IdentifyStatus.ChooseFamily, families: families)),
        };
    }

    /// <summary>
    /// True when the ancestors of <paramref name="node"/> match chain[level+1..].
    /// Reaching the family root early counts as a match: the tree simply doesn't record older ancestors.
    /// </summary>
    private static bool AncestorsMatch(Node node, string[] chain, int level, Dictionary<Guid, Node> nodes)
    {
        var current = node;
        for (var i = level + 1; i < chain.Length; i++)
        {
            if (current.FatherId is not { } fatherId || !nodes.TryGetValue(fatherId, out var father)) return true;
            if (father.NormalizedName != chain[i]) return false;
            current = father;
        }
        return true;
    }

    private static string FullName(Node node, Dictionary<Guid, Node> nodes)
    {
        var parts = new List<string>(FullNameParts);
        Node? current = node;
        while (current is not null && parts.Count < FullNameParts)
        {
            parts.Add(current.Name);
            current = current.FatherId is { } id ? nodes.GetValueOrDefault(id) : null;
        }
        return string.Join(' ', parts);
    }
}
