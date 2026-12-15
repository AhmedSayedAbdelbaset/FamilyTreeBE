using FamilyTree.Application.Abstractions;
using FamilyTree.Domain;
using Microsoft.EntityFrameworkCore;

namespace FamilyTree.Infrastructure.Persistence;

public class FamilyTreeDbContext(DbContextOptions<FamilyTreeDbContext> options) : DbContext(options), IFamilyTreeDbContext
{
    public DbSet<Family> Families => Set<Family>();
    public DbSet<Person> Persons => Set<Person>();
    public DbSet<PersonVersion> PersonVersions => Set<PersonVersion>();
    public DbSet<BranchManager> BranchManagers => Set<BranchManager>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Family>(b =>
        {
            b.ToTable("Families");
            b.HasKey(f => f.Id);
            b.Property(f => f.Name).HasMaxLength(Family.NameMaxLength).IsRequired();
            b.Property(f => f.NormalizedName).HasMaxLength(Family.NameMaxLength).IsRequired();
            b.Property(f => f.Location).HasMaxLength(Family.LocationMaxLength).IsRequired();
            b.Property(f => f.NormalizedLocation).HasMaxLength(Family.LocationMaxLength).IsRequired();
            b.Property(f => f.OwnerEmail).HasMaxLength(Guard.EmailMaxLength);
            b.Property(f => f.OwnerCodeHash).HasMaxLength(Family.CodeHashMaxLength);
            b.HasIndex(f => new { f.NormalizedName, f.NormalizedLocation }).IsUnique();
            b.HasMany(f => f.Members).WithOne(p => p.Family).HasForeignKey(p => p.FamilyId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Person>(b =>
        {
            b.ToTable("Persons");
            b.HasKey(p => p.Id);
            b.Property(p => p.Name).HasMaxLength(Person.NameMaxLength).IsRequired();
            b.Property(p => p.NormalizedName).HasMaxLength(Person.NameMaxLength).IsRequired();
            b.Property(p => p.Phone).HasMaxLength(Guard.PhoneMaxLength);
            b.Property(p => p.DeletedBy).HasMaxLength(PersonVersion.ChangedByMaxLength);
            b.HasIndex(p => new { p.FamilyId, p.NormalizedName });
            b.HasOne(p => p.Father).WithMany(p => p.Sons).HasForeignKey(p => p.FatherId).OnDelete(DeleteBehavior.Restrict);
            // Soft delete: deleted people are hidden everywhere unless a query asks for them.
            b.HasQueryFilter(p => !p.IsDeleted);
        });

        modelBuilder.Entity<PersonVersion>(b =>
        {
            b.ToTable("PersonVersions");
            b.HasKey(v => v.Id);
            b.Property(v => v.Name).HasMaxLength(Person.NameMaxLength).IsRequired();
            b.Property(v => v.Phone).HasMaxLength(Guard.PhoneMaxLength);
            b.Property(v => v.ChangedBy).HasMaxLength(PersonVersion.ChangedByMaxLength).IsRequired();
            b.HasIndex(v => new { v.PersonId, v.ChangedAt });
            b.HasOne<Person>().WithMany().HasForeignKey(v => v.PersonId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<BranchManager>(b =>
        {
            b.ToTable("BranchManagers");
            b.HasKey(m => m.Id);
            b.Property(m => m.Email).HasMaxLength(Guard.EmailMaxLength).IsRequired();
            b.Property(m => m.CodeHash).HasMaxLength(Family.CodeHashMaxLength).IsRequired();
            b.Ignore(m => m.IsActive);
            b.HasIndex(m => new { m.FamilyId, m.PersonId });
            b.HasOne<Family>().WithMany().HasForeignKey(m => m.FamilyId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne<Person>().WithMany().HasForeignKey(m => m.PersonId).OnDelete(DeleteBehavior.NoAction);
            b.HasMany(m => m.Branches).WithOne().HasForeignKey(x => x.ManagerId).OnDelete(DeleteBehavior.Cascade);
            b.Navigation(m => m.Branches).AutoInclude();
        });

        modelBuilder.Entity<ManagedBranch>(b =>
        {
            b.ToTable("ManagedBranches");
            b.HasKey(x => x.Id);
            // Ids are set in code; this makes rows added to a loaded manager count as new.
            b.Property(x => x.Id).ValueGeneratedNever();
            b.HasIndex(x => new { x.ManagerId, x.HeadPersonId }).IsUnique();
            b.HasOne<Person>().WithMany().HasForeignKey(x => x.HeadPersonId).OnDelete(DeleteBehavior.NoAction);
        });
    }
}
