using FamilyTree.Domain;
using Microsoft.EntityFrameworkCore;

namespace FamilyTree.Application.Abstractions;

public interface IFamilyTreeDbContext
{
    DbSet<Family> Families { get; }
    DbSet<Person> Persons { get; }
    DbSet<PersonVersion> PersonVersions { get; }
    DbSet<BranchManager> BranchManagers { get; }
    DbSet<ChangeRequest> ChangeRequests { get; }
    DbSet<AuditEntry> AuditEntries { get; }
    DbSet<TEntity> Set<TEntity>() where TEntity : class;
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
