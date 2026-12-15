using FamilyTree.Application.Access;
using FamilyTree.Application.Services;
using FamilyTree.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace FamilyTree.Tests;

/// <summary>An in-memory SQLite database (foreign keys enforced) per test.</summary>
public sealed class TestDb : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    public TestDb()
    {
        _connection.Open();
        using var db = NewContext();
        db.Database.EnsureCreated();
    }

    /// <summary>A fresh context, so assertions read what was really saved.</summary>
    public FamilyTreeDbContext NewContext() =>
        new(new DbContextOptionsBuilder<FamilyTreeDbContext>().UseSqlite(_connection).Options);

    /// <summary>Alias of <see cref="NewContext"/> for reading rows in assertions.</summary>
    public FamilyTreeDbContext NodesContext() => NewContext();

    public FamilyService Families(ICurrentAccess access)
    {
        var db = NewContext();
        return new FamilyService(db, access, new EditorGuard(db, access));
    }

    public PersonService Persons(ICurrentAccess access)
    {
        var db = NewContext();
        return new PersonService(db, new EditorGuard(db, access));
    }

    public AccessService Access(ICurrentAccess access)
    {
        var db = NewContext();
        return new AccessService(db, new IdentificationService(db), new EditorGuard(db, access), access);
    }

    public ManagerService Managers(ICurrentAccess access)
    {
        var db = NewContext();
        var guard = new EditorGuard(db, access);
        return new ManagerService(db, guard, new AccessService(db, new IdentificationService(db), guard, access));
    }

    public void Dispose() => _connection.Dispose();
}

/// <summary>Lets a test say who is calling: a visitor (null), a member, the owner...</summary>
public sealed class FakeAccess : ICurrentAccess
{
    public AccessGrant? Grant { get; set; }
}
