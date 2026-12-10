using FamilyTree.Application.Abstractions;
using FamilyTree.Application.Contracts;
using FamilyTree.Domain;
using Microsoft.EntityFrameworkCore;

namespace FamilyTree.Application.Services;

internal static class FamilyQueries
{
    public static IQueryable<FamilyDto> SelectDto(this IQueryable<Family> families) =>
        families.Select(f => new FamilyDto(
            f.Id,
            f.Name,
            f.Location,
            f.Members.Where(m => m.FatherId == null).Select(m => (Guid?)m.Id).FirstOrDefault(),
            f.Members.Count));

    public static async Task<FamilyDto> GetDtoAsync(this IFamilyTreeDbContext db, Guid familyId, CancellationToken ct) =>
        await db.Families.Where(f => f.Id == familyId).SelectDto().FirstOrDefaultAsync(ct)
        ?? throw NotFoundException.Family();

    /// <summary>Next free birth order among the sons of <paramref name="fatherId"/>.</summary>
    public static async Task<int> NextBirthOrderAsync(this IFamilyTreeDbContext db, Guid fatherId, CancellationToken ct) =>
        (await db.Persons.Where(p => p.FatherId == fatherId).MaxAsync(p => (int?)p.BirthOrder, ct) ?? 0) + 1;
}
