using FamilyTree.Domain;
using Microsoft.EntityFrameworkCore;

namespace FamilyTree.Application.Abstractions;

public interface IFamilyTreeDbContext
{
    DbSet<Family> Families { get; }
    DbSet<Person> Persons { get; }
    DbSet<PersonVersion> PersonVersions { get; }
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
