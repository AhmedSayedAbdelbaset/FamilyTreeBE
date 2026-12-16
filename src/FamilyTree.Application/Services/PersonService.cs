using FamilyTree.Application.Abstractions;
using FamilyTree.Application.Access;
using FamilyTree.Application.Contracts;
using FamilyTree.Domain;
using Microsoft.EntityFrameworkCore;

namespace FamilyTree.Application.Services;

/// <summary>
/// Changes to people in the tree. Every change needs the owner's (or the branch manager's) code.
/// Deletes are soft and every edit keeps the previous values, so both can be undone.
/// </summary>
public class PersonService(IFamilyTreeDbContext db, EditorGuard guard, AuditTrail audit)
{
    public async Task<PersonDto> AddSonAsync(AddSonRequest request, CancellationToken ct)
    {
        var father = await FindAsync(request.FatherId, ct);
        var actor = await guard.RequireEditorAsync(father.FamilyId, father.Id, ct);
        var son = await AddSonCoreAsync(father, request, ct);
        audit.Write(father.FamilyId, actor.Name, "AddSon", $"أضاف {son.Name} ابن لـ {await FullNameAsync(father, ct)}", son.Id);
        await db.SaveChangesAsync(ct);
        return son.ToDto();
    }

    /// <summary>Adds a chain of descendants: names[0] is a son of the person, names[1] his son, and so on.</summary>
    public async Task<AddLineageResult> AddLineageAsync(Guid personId, AddLineageRequest request, CancellationToken ct)
    {
        var person = await FindAsync(personId, ct);
        var actor = await guard.RequireEditorAsync(person.FamilyId, person.Id, ct);
        var last = await AddLineageCoreAsync(person, request.Names, null, null, ct);
        audit.Write(person.FamilyId, actor.Name, "AddSon",
            $"أضاف {string.Join(" ← ", request.Names ?? [])} تحت {await FullNameAsync(person, ct)}", last.Id);
        await db.SaveChangesAsync(ct);
        return new AddLineageResult(last.Id);
    }

    public async Task<PersonDto> UpdateAsync(Guid id, UpdatePersonRequest request, CancellationToken ct)
    {
        var person = await FindAsync(id, ct);
        var actor = await guard.RequireEditorAsync(person.FamilyId, person.Id, ct);
        var changes = await UpdateCoreAsync(person, request, actor.Name, ct);
        if (changes is not null)
            audit.Write(person.FamilyId, actor.Name, "Edit", $"عدّل {await FullNameAsync(person, ct)}: {changes}", person.Id);
        await db.SaveChangesAsync(ct);
        return person.ToDto();
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var person = await FindAsync(id, ct);
        var actor = await guard.RequireEditorAsync(person.FamilyId, person.Id, ct);
        if (!actor.IsOwner && (person.Id == actor.Grant.PersonId || (await guard.BranchHeadsAsync(actor.Grant, ct)).Contains(person.Id)))
            throw new DomainException("مينفعش تحذف نفسك أو رأس فرع إنت مسؤول عنه.");
        var fullName = await FullNameAsync(person, ct);
        await DeleteCoreAsync(person, actor.Name, ct);
        audit.Write(person.FamilyId, actor.Name, "Delete", $"حذف {fullName}", person.Id);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Brings back a deleted person in his old place among his brothers.</summary>
    public async Task<PersonDto> RestoreAsync(Guid id, CancellationToken ct)
    {
        var person = await db.Persons.IgnoreQueryFilters().FirstOrDefaultAsync(p => p.Id == id && p.IsDeleted, ct)
                     ?? throw NotFoundException.Person();
        var actor = await guard.RequireEditorAsync(person.FamilyId, person.FatherId, ct);

        if (person.FatherId is not { } fatherId || !await db.Persons.AnyAsync(p => p.Id == fatherId, ct))
            throw new DomainException("أبوه محذوف. رجّع الأب الأول.");

        person.Restore();
        var brothers = await OrderedSonsAsync(fatherId, except: person.Id, ct);
        brothers.Insert(Math.Min(person.BirthOrder, brothers.Count + 1) - 1, person);
        Renumber(brothers);
        audit.Write(person.FamilyId, actor.Name, "Restore", $"رجّع {await FullNameAsync(person, ct)} للشجرة", person.Id);
        await db.SaveChangesAsync(ct);
        return person.ToDto();
    }

    public async Task<IReadOnlyList<DeletedPersonDto>> GetDeletedAsync(Guid familyId, CancellationToken ct)
    {
        var actor = await guard.RequireEditorAsync(familyId, null, ct);
        var nodes = await db.NodesAsync(familyId, ct, includeDeleted: true);
        var heads = await guard.BranchHeadsAsync(actor.Grant, ct);
        bool Visible(Person p) => actor.IsOwner || heads.Any(h => Lineage.IsSelfOrDescendantOf(p.Id, h, nodes));
        var alive = (await db.Persons.Where(p => p.FamilyId == familyId).Select(p => p.Id).ToListAsync(ct)).ToHashSet();

        var deleted = await db.Persons.IgnoreQueryFilters().AsNoTracking()
            .Where(p => p.FamilyId == familyId && p.IsDeleted)
            .OrderByDescending(p => p.DeletedAt)
            .ToListAsync(ct);

        return deleted.Where(Visible).Select(p => new DeletedPersonDto(
                p.Id, p.FatherId, Lineage.FullName(p.Id, nodes), p.DeletedAt, p.DeletedBy,
                CanRestore: p.FatherId is { } f && alive.Contains(f)))
            .ToList();
    }

    public async Task<IReadOnlyList<PersonVersionDto>> GetVersionsAsync(Guid id, CancellationToken ct)
    {
        var person = await FindAsync(id, ct);
        await guard.RequireEditorAsync(person.FamilyId, person.Id, ct);
        return await db.PersonVersions.AsNoTracking()
            .Where(v => v.PersonId == id)
            .OrderByDescending(v => v.ChangedAt)
            .Select(v => v.ToDto())
            .ToListAsync(ct);
    }

    /// <summary>Puts back the values a person had before an edit. The current values are kept as a version too.</summary>
    public async Task<PersonDto> RevertAsync(Guid id, Guid versionId, CancellationToken ct)
    {
        var person = await FindAsync(id, ct);
        var actor = await guard.RequireEditorAsync(person.FamilyId, person.Id, ct);
        var version = await db.PersonVersions.FirstOrDefaultAsync(v => v.Id == versionId && v.PersonId == id, ct)
                      ?? throw new NotFoundException("النسخة دي مش موجودة.");

        var changes = await UpdateCoreAsync(person,
            new UpdatePersonRequest(version.Name, version.BirthOrder, version.BirthDate, version.DeathDate, version.Phone, version.Job),
            $"{actor.Name} (رجوع لنسخة قديمة)", ct);
        if (changes is not null)
            audit.Write(person.FamilyId, actor.Name, "Revert", $"رجّع بيانات {await FullNameAsync(person, ct)} لنسخة قديمة: {changes}", person.Id);
        await db.SaveChangesAsync(ct);
        return person.ToDto();
    }

    // ---- core operations, also used when a request is approved (no permission checks here) ----

    internal async Task<Person> AddSonCoreAsync(Person father, AddSonRequest request, CancellationToken ct)
    {
        var lastOrder = await db.NextBirthOrderAsync(father.Id, ct);
        var son = Person.CreateSon(father, request.Name, lastOrder, request.BirthDate, request.DeathDate, request.Phone, request.Job);
        db.Persons.Add(son);

        if (request.BirthOrder is { } wanted && wanted < lastOrder)
        {
            var brothers = await OrderedSonsAsync(father.Id, except: son.Id, ct);
            brothers.Insert(wanted - 1, son);
            Renumber(brothers);
        }

        await db.SaveChangesAsync(ct);
        return son;
    }

    /// <summary>The last person gets <paramref name="birthDate"/> and <paramref name="phone"/>.</summary>
    internal async Task<Person> AddLineageCoreAsync(Person person, IReadOnlyList<string>? names,
        DateOnly? birthDate, string? phone, CancellationToken ct, string? job = null)
    {
        if (names is not { Count: > 0 }) throw new DomainException("مفيش أسماء للإضافة.");

        var current = person;
        var order = await db.NextBirthOrderAsync(current.Id, ct);
        for (var i = 0; i < names.Count; i++)
        {
            var last = i == names.Count - 1;
            current = Person.CreateSon(current, names[i], order, last ? birthDate : null, null, last ? phone : null, last ? job : null);
            db.Persons.Add(current);
            order = 1; // every following person is the first son of a brand-new person
        }

        await db.SaveChangesAsync(ct);
        return current;
    }

    /// <summary>Applies the edit and keeps the old values. Returns what changed (Arabic), or null if nothing did.</summary>
    internal async Task<string?> UpdateCoreAsync(Person person, UpdatePersonRequest request, string changedBy, CancellationToken ct)
    {
        var before = PersonVersion.Of(person, changedBy);
        var orderChanged = person.BirthOrder != request.BirthOrder;
        person.Update(request.Name, request.BirthOrder, request.BirthDate, request.DeathDate, request.Phone, request.Job);

        var changed = before.Name != person.Name || orderChanged || before.BirthDate != person.BirthDate
                      || before.DeathDate != person.DeathDate || before.Phone != person.Phone
                      || before.Job != person.Job;
        if (!changed) return null;
        db.PersonVersions.Add(before);

        // Moving a son to position N shifts his brothers so the order stays 1, 2, 3... with no ties.
        if (orderChanged && person.FatherId is { } fatherId)
        {
            var brothers = await OrderedSonsAsync(fatherId, except: person.Id, ct);
            brothers.Insert(Math.Min(request.BirthOrder, brothers.Count + 1) - 1, person);
            Renumber(brothers);
        }
        return Describe(before, person);
    }

    /// <summary>"الاسم: أحمد ← احمد، الميلاد: — ← 1990-01-01"</summary>
    private static string Describe(PersonVersion before, Person after)
    {
        var parts = new List<string>();
        void Add(string label, object? from, object? to)
        {
            var a = from?.ToString() ?? "—";
            var b = to?.ToString() ?? "—";
            if (a != b) parts.Add($"{label}: {a} ← {b}");
        }
        Add("الاسم", before.Name, after.Name);
        Add("الترتيب", before.BirthOrder, after.BirthOrder);
        Add("الميلاد", before.BirthDate?.ToString("yyyy-MM-dd"), after.BirthDate?.ToString("yyyy-MM-dd"));
        Add("الوفاة", before.DeathDate?.ToString("yyyy-MM-dd"), after.DeathDate?.ToString("yyyy-MM-dd"));
        Add("التليفون", before.Phone, after.Phone);
        Add("الوظيفة", before.Job, after.Job);
        return parts.Count == 0 ? "بدون تغيير" : string.Join("، ", parts);
    }

    internal async Task<string> FullNameAsync(Person person, CancellationToken ct) =>
        Lineage.FullName(person.Id, await db.NodesAsync(person.FamilyId, ct, includeDeleted: true));

    internal async Task DeleteCoreAsync(Person person, string deletedBy, CancellationToken ct)
    {
        if (person.FatherId is not { } fatherId) throw new DomainException("مينفعش تمسح أول الشجرة.");
        if (await db.Persons.AnyAsync(p => p.FatherId == person.Id, ct))
            throw new DomainException("مينفعش تمسح شخص ليه أولاد. امسح أولاده الأول.");

        person.MarkDeleted(deletedBy);
        Renumber(await OrderedSonsAsync(fatherId, except: person.Id, ct)); // close the gap
    }

    internal async Task<Person> FindAsync(Guid id, CancellationToken ct) =>
        await db.Persons.FirstOrDefaultAsync(p => p.Id == id, ct) ?? throw NotFoundException.Person();

    private Task<List<Person>> OrderedSonsAsync(Guid fatherId, Guid except, CancellationToken ct) =>
        db.Persons.Where(p => p.FatherId == fatherId && p.Id != except)
            .OrderBy(p => p.BirthOrder).ThenBy(p => p.CreatedAt)
            .ToListAsync(ct);

    private static void Renumber(List<Person> sons)
    {
        for (var i = 0; i < sons.Count; i++) sons[i].SetBirthOrder(i + 1);
    }
}
