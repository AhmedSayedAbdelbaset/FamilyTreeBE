using FamilyTree.Application.Abstractions;
using FamilyTree.Application.Access;
using FamilyTree.Application.Requests;
using FamilyTree.Application.Services;
using FamilyTree.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace FamilyTree.Tests;

/// <summary>An in-memory SQLite database (foreign keys enforced) per test, and the services wired to it.</summary>
public sealed class TestDb : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    public TestDb()
    {
        _connection.Open();
        using var db = NewContext();
        db.Database.EnsureCreated();
    }

    /// <summary>E-mails "sent" by the services.</summary>
    public FakeEmailSender Emails { get; } = new();

    /// <summary>A fresh context, so assertions read what was really saved.</summary>
    public FamilyTreeDbContext NewContext() =>
        new(new DbContextOptionsBuilder<FamilyTreeDbContext>().UseSqlite(_connection).Options);

    /// <summary>Alias of <see cref="NewContext"/> for reading rows in assertions.</summary>
    public FamilyTreeDbContext NodesContext() => NewContext();

    private sealed record Wiring(FamilyTreeDbContext Db, EditorGuard Guard, AuditTrail Audit);

    private Wiring Wire(ICurrentAccess access)
    {
        var db = NewContext();
        var guard = new EditorGuard(db, access);
        return new Wiring(db, guard, new AuditTrail(db, guard));
    }

    public FamilyService Families(ICurrentAccess access)
    {
        var w = Wire(access);
        return new FamilyService(w.Db, access, w.Guard, w.Audit);
    }

    public PersonService Persons(ICurrentAccess access)
    {
        var w = Wire(access);
        return new PersonService(w.Db, w.Guard, w.Audit);
    }

    public AccessService Access(ICurrentAccess access)
    {
        var w = Wire(access);
        return new AccessService(w.Db, new IdentificationService(w.Db), w.Guard, access, w.Audit);
    }

    public ManagerService Managers(ICurrentAccess access)
    {
        var w = Wire(access);
        return new ManagerService(w.Db, w.Guard,
            new AccessService(w.Db, new IdentificationService(w.Db), w.Guard, access, w.Audit), w.Audit);
    }

    public RequestService Requests(ICurrentAccess access)
    {
        var w = Wire(access);
        return new RequestService(w.Db, access, w.Guard, new PersonService(w.Db, w.Guard, w.Audit), w.Audit,
            new RequestNotifier(w.Db, Emails));
    }

    public AuditTrail Audit(ICurrentAccess access) => Wire(access).Audit;

    public void Dispose() => _connection.Dispose();
}

/// <summary>Lets a test say who is calling: a visitor (null), a member, the owner...</summary>
public sealed class FakeAccess : ICurrentAccess
{
    public AccessGrant? Grant { get; set; }
}

public sealed record SentEmail(IReadOnlyCollection<string> To, string Subject, string Body);

public sealed class FakeEmailSender : IEmailSender
{
    public List<SentEmail> Sent { get; } = [];

    public Task SendAsync(IReadOnlyCollection<string> to, string subject, string htmlBody, CancellationToken ct)
    {
        Sent.Add(new SentEmail(to, subject, htmlBody));
        return Task.CompletedTask;
    }
}
