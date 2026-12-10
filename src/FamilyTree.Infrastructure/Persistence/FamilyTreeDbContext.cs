using FamilyTree.Application.Abstractions;
using FamilyTree.Domain;
using Microsoft.EntityFrameworkCore;

namespace FamilyTree.Infrastructure.Persistence;

public class FamilyTreeDbContext(DbContextOptions<FamilyTreeDbContext> options) : DbContext(options), IFamilyTreeDbContext
{
    public DbSet<Family> Families => Set<Family>();
    public DbSet<Person> Persons => Set<Person>();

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
            b.HasIndex(f => new { f.NormalizedName, f.NormalizedLocation }).IsUnique();
            b.HasMany(f => f.Members).WithOne(p => p.Family).HasForeignKey(p => p.FamilyId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Person>(b =>
        {
            b.ToTable("Persons");
            b.HasKey(p => p.Id);
            b.Property(p => p.Name).HasMaxLength(Person.NameMaxLength).IsRequired();
            b.Property(p => p.NormalizedName).HasMaxLength(Person.NameMaxLength).IsRequired();
            b.HasIndex(p => new { p.FamilyId, p.NormalizedName });
            b.HasOne(p => p.Father).WithMany(p => p.Sons).HasForeignKey(p => p.FatherId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
