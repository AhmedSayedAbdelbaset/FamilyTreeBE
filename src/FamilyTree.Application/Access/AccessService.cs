using FamilyTree.Domain;
using FamilyTree.Application.Abstractions;
using FamilyTree.Application.Contracts;
using FamilyTree.Application.Services;
using Microsoft.EntityFrameworkCore;

namespace FamilyTree.Application.Access;

/// <summary>Turns a secret code or a member's four-part name into an <see cref="AccessGrant"/>.</summary>
public class AccessService(IFamilyTreeDbContext db, IdentificationService identification, EditorGuard guard, ICurrentAccess access, AuditTrail audit)
{
    /// <summary>The caller's grant for this family if it still works (a changed code ends it), otherwise null.</summary>
    public async Task<AccessGrant?> CurrentAsync(Guid familyId, CancellationToken ct)
    {
        var grant = access.Grant;
        if (grant is null || grant.FamilyId != familyId) return null;
        if (grant.Role == AccessRole.Member) return grant;
        try
        {
            await guard.RequireEditorAsync(familyId, null, ct);
            return grant;
        }
        catch (AccessDeniedException)
        {
            return null;
        }
    }

    public async Task<AccessGrant> UnlockAsync(Guid familyId, UnlockRequest request, CancellationToken ct)
    {
        var family = await db.Families.FirstOrDefaultAsync(f => f.Id == familyId, ct)
                     ?? throw NotFoundException.Family();

        if (SecretCodes.Verify(request.Code, family.OwnerCodeHash))
        {
            // An older tree doesn't know who the owner is yet: the person he picked is him.
            if (family.OwnerPersonId is null && request.PersonId is { } picked
                && await db.Persons.AnyAsync(p => p.Id == picked && p.FamilyId == familyId, ct))
            {
                family.SetOwnerPerson(picked);
                await db.SaveChangesAsync(ct);
            }
            return new AccessGrant(familyId, AccessRole.Owner, family.OwnerCodeStamp, family.OwnerPersonId, null, "صاحب الشجرة");
        }

        var managers = await db.BranchManagers.AsNoTracking()
            .Where(m => m.FamilyId == familyId && m.RemovedAt == null)
            .ToListAsync(ct);
        var manager = managers.FirstOrDefault(m => SecretCodes.Verify(request.Code, m.CodeHash))
                      ?? throw AccessDeniedException.WrongCode();

        var nodes = await db.NodesAsync(familyId, ct, includeDeleted: true);
        return new AccessGrant(familyId, AccessRole.Manager, manager.CodeStamp, manager.PersonId, manager.Id,
            Lineage.FullName(manager.PersonId, nodes));
    }

    /// <summary>"أنا فلان": he picked himself from the tree. Not verified; it only shows phones and signs his requests.</summary>
    public async Task<AccessGrant> PickedMemberAsync(Guid familyId, Guid personId, CancellationToken ct)
    {
        if (!await db.Persons.AnyAsync(p => p.Id == personId && p.FamilyId == familyId, ct))
            throw new DomainException("الاسم اللي اخترته مش في الشجرة دي.");
        var nodes = await db.NodesAsync(familyId, ct, includeDeleted: false);
        return new AccessGrant(familyId, AccessRole.Member, 0, personId, null, Lineage.FullName(personId, nodes));
    }

    /// <summary>Heads of the branches the grant's manager looks after; the page uses them to show edit buttons.</summary>
    public Task<IReadOnlyList<Guid>> BranchHeadsAsync(AccessGrant grant, CancellationToken ct) =>
        guard.BranchHeadsAsync(grant, ct);


    public async Task<MemberAccessResult> MemberAsync(Guid familyId, MemberAccessRequest request, CancellationToken ct)
    {
        var result = await identification.IdentifyAsync(new IdentifyRequest(
            request.FirstName, request.FatherName, request.GrandfatherName, request.GreatGrandfatherName,
            FamilyName: string.Empty, Location: null, FamilyId: familyId), ct);

        if (result.Status != IdentifyStatus.Found)
            return new MemberAccessResult(result.Status, result.Persons, result.MissingNames, null);

        var match = request.PersonId is { } chosen
            ? result.Persons.FirstOrDefault(p => p.Id == chosen)
            : result.Persons.Count == 1 ? result.Persons[0] : null;

        var grant = match is null ? null : new AccessGrant(familyId, AccessRole.Member, 0, match.Id, null, match.FullName);
        return new MemberAccessResult(IdentifyStatus.Found, result.Persons, [], grant);
    }

    /// <summary>
    /// The owner (or a branch manager) sets a new code for himself, or gets a random one.
    /// Everyone who used the old code must enter the new one.
    /// </summary>
    public async Task<ChangeCodeResult> ChangeCodeAsync(Guid familyId, ChangeCodeRequest request, CancellationToken ct)
    {
        var actor = await guard.RequireEditorAsync(familyId, null, ct);
        var code = string.IsNullOrWhiteSpace(request.NewCode) ? SecretCodes.Generate() : SecretCodes.Validate(request.NewCode);
        await EnsureUnusedAsync(familyId, code, ct);

        if (actor.IsOwner)
        {
            var family = await db.Families.FirstAsync(f => f.Id == familyId, ct);
            family.SetOwnerCode(SecretCodes.Hash(code));
            audit.Write(familyId, actor.Name, "ChangeCode", "غيّر الكود السري للشجرة");
            await db.SaveChangesAsync(ct);
            return new ChangeCodeResult(code, actor.Grant with { Stamp = family.OwnerCodeStamp });
        }

        var manager = await db.BranchManagers.FirstAsync(m => m.Id == actor.Grant.ManagerId, ct);
        manager.SetCode(SecretCodes.Hash(code));
        audit.Write(familyId, actor.Name, "ChangeCode", "غيّر الكود السري بتاعه", manager.PersonId);
        await db.SaveChangesAsync(ct);
        return new ChangeCodeResult(code, actor.Grant with { Stamp = manager.CodeStamp });
    }

    /// <summary>Two people in one family can't share a code: entering it must say who you are.</summary>
    internal async Task EnsureUnusedAsync(Guid familyId, string code, CancellationToken ct)
    {
        var family = await db.Families.AsNoTracking().FirstAsync(f => f.Id == familyId, ct);
        var hashes = await db.BranchManagers.AsNoTracking()
            .Where(m => m.FamilyId == familyId && m.RemovedAt == null)
            .Select(m => m.CodeHash)
            .ToListAsync(ct);
        if (SecretCodes.Verify(code, family.OwnerCodeHash) || hashes.Any(h => SecretCodes.Verify(code, h)))
            throw new Domain.DomainException("الكود ده مستخدم في الشجرة. اختار كود تاني.");
    }
}
