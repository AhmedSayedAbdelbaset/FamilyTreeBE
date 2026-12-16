using FamilyTree.Application.Abstractions;
using FamilyTree.Application.Access;
using FamilyTree.Application.Contracts;
using FamilyTree.Domain;
using Microsoft.EntityFrameworkCore;

namespace FamilyTree.Application.Services;

public class FamilyService(IFamilyTreeDbContext db, ICurrentAccess access, EditorGuard guard, AuditTrail audit)
{
    public async Task<IReadOnlyList<FamilyDto>> SearchAsync(string? name, CancellationToken ct)
    {
        var normalized = NameNormalizer.Normalize(name);
        var query = db.Families.AsNoTracking();
        if (normalized.Length > 0) query = query.Where(f => f.NormalizedName == normalized);
        return await query.OrderBy(f => f.Name).ThenBy(f => f.Location).SelectDto().Take(50).ToListAsync(ct);
    }

    /// <summary>
    /// Creates a family and the paternal chain of the person who registers it. He becomes the owner:
    /// the tree gets a secret code that is returned once.
    /// <paramref name="request"/>.Lineage goes from the oldest ancestor (the family root) down to the person.
    /// </summary>
    public async Task<CreateFamilyResult> CreateAsync(CreateFamilyRequest request, CancellationToken ct)
    {
        if (request.Lineage is not { Count: > 0 })
            throw new DomainException("لازم تكتب اسمك واسم أبوك وجدك.");

        var code = SecretCodes.Generate();
        var family = Family.Create(request.Name, request.Location, request.OwnerEmail, SecretCodes.Hash(code));

        var exists = await db.Families.AnyAsync(
            f => f.NormalizedName == family.NormalizedName && f.NormalizedLocation == family.NormalizedLocation, ct);
        if (exists) throw new DomainException($"عائلة {family.Name} في {family.Location} موجودة بالفعل.");

        var current = Person.CreateRoot(family.Id, request.Lineage[0]);
        family.Members.Add(current);
        foreach (var name in request.Lineage.Skip(1))
        {
            current = Person.CreateSon(current, name, birthOrder: 1);
            family.Members.Add(current);
        }

        family.SetOwnerPerson(current.Id);
        db.Families.Add(family);
        audit.Write(family.Id, "صاحب الشجرة", "CreateTree",
            $"عمل شجرة عائلة {family.Name} ({family.Location}) وبدأها بـ {string.Join(" ← ", request.Lineage)}", current.Id);
        await db.SaveChangesAsync(ct);

        var grant = new AccessGrant(family.Id, AccessRole.Owner, family.OwnerCodeStamp, current.Id, null, "صاحب الشجرة");
        return new CreateFamilyResult(await db.GetDtoAsync(family.Id, ct), current.Id, code, grant);
    }

    public async Task<FamilyTreeDto> GetTreeAsync(Guid familyId, CancellationToken ct)
    {
        var family = await db.GetDtoAsync(familyId, ct);
        var withPhones = access.Grant?.FamilyId == familyId;
        var persons = await db.Persons.AsNoTracking()
            .Where(p => p.FamilyId == familyId)
            .OrderBy(p => p.BirthOrder).ThenBy(p => p.CreatedAt)
            .ToListAsync(ct);
        var ownerPersonId = await db.Families.Where(f => f.Id == familyId).Select(f => f.OwnerPersonId).FirstOrDefaultAsync(ct);
        var managerIds = await db.BranchManagers.Where(m => m.FamilyId == familyId && m.RemovedAt == null)
            .Select(m => m.PersonId).ToListAsync(ct);
        var holders = managerIds.Concat(ownerPersonId is { } o ? [o] : []).Distinct().ToList();
        return new FamilyTreeDto(family, persons.Select(p => p.ToDto(withPhones)).ToList(), holders);
    }

    /// <summary>Adds an ancestor above the current root; he becomes the new root. Owner only.</summary>
    public async Task<PersonDto> AddRootFatherAsync(Guid familyId, AddRootFatherRequest request, CancellationToken ct)
    {
        var actor = await guard.RequireOwnerAsync(familyId, ct);
        var root = await db.Persons.FirstOrDefaultAsync(p => p.FamilyId == familyId && p.FatherId == null, ct)
                   ?? throw NotFoundException.Family();

        var newRoot = Person.CreateRoot(familyId, request.Name);
        db.Persons.Add(newRoot);
        root.AttachToFather(newRoot);
        audit.Write(familyId, actor.Name, "AddRootFather", $"أضاف {newRoot.Name} أبو {root.Name} في أول الشجرة", newRoot.Id);
        await db.SaveChangesAsync(ct);
        return newRoot.ToDto();
    }

    public async Task<OwnerSettingsDto> GetOwnerSettingsAsync(Guid familyId, CancellationToken ct)
    {
        await guard.RequireOwnerAsync(familyId, ct);
        var email = await db.Families.Where(f => f.Id == familyId).Select(f => f.OwnerEmail).FirstAsync(ct);
        return new OwnerSettingsDto(email);
    }

    public async Task<OwnerSettingsDto> ChangeOwnerEmailAsync(Guid familyId, ChangeEmailRequest request, CancellationToken ct)
    {
        var actor = await guard.RequireOwnerAsync(familyId, ct);
        var family = await db.Families.FirstAsync(f => f.Id == familyId, ct);
        family.SetOwnerEmail(request.Email);
        audit.Write(familyId, actor.Name, "ChangeEmail", "غيّر إيميل الإشعارات");
        await db.SaveChangesAsync(ct);
        return new OwnerSettingsDto(family.OwnerEmail);
    }
}
