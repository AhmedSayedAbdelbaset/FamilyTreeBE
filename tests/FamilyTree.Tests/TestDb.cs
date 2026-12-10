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

    public void Dispose() => _connection.Dispose();
}
