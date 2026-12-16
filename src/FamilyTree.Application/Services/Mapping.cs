using FamilyTree.Application.Contracts;
using FamilyTree.Domain;

namespace FamilyTree.Application.Services;

internal static class Mapping
{
    /// <param name="withPhone">Phones are for family members only.</param>
    public static PersonDto ToDto(this Person p, bool withPhone = true) =>
        new(p.Id, p.FatherId, p.Name, p.BirthOrder, p.BirthDate, p.DeathDate, withPhone ? p.Phone : null, p.Job);

    public static PersonVersionDto ToDto(this PersonVersion v) =>
        new(v.Id, v.Name, v.BirthOrder, v.BirthDate, v.DeathDate, v.Phone, v.ChangedAt, v.ChangedBy, v.Job);
}
