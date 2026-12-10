using FamilyTree.Application.Contracts;
using FamilyTree.Domain;

namespace FamilyTree.Application.Services;

internal static class Mapping
{
    public static PersonDto ToDto(this Person p) =>
        new(p.Id, p.FatherId, p.Name, p.BirthOrder, p.BirthDate, p.DeathDate);
}
