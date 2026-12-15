using FamilyTree.Application.Abstractions;
using FamilyTree.Application.Contracts;
using FamilyTree.Application.Services;
using Microsoft.EntityFrameworkCore;

namespace FamilyTree.Application.Access;

/// <summary>Turns a secret code or a member's four-part name into an <see cref="AccessGrant"/>.</summary>
public class AccessService(IFamilyTreeDbContext db, IdentificationService identification, EditorGuard guard, ICurrentAccess access)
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
        var family = await db.Families.AsNoTracking().FirstOrDefaultAsync(f => f.Id == familyId, ct)
                     ?? throw NotFoundException.Family();

        if (SecretCodes.Verify(request.Code, family.OwnerCodeHash))
            return new AccessGrant(familyId, AccessRole.Owner, family.OwnerCodeStamp, null, null, "صاحب الشجرة");

        throw AccessDeniedException.WrongCode();
    }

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

    /// <summary>Owner sets a new code (or gets a random one). Everyone who used the old code must enter the new one.</summary>
    public async Task<ChangeCodeResult> ChangeCodeAsync(Guid familyId, ChangeCodeRequest request, CancellationToken ct)
    {
        var actor = await guard.RequireOwnerAsync(familyId, ct);
        var code = string.IsNullOrWhiteSpace(request.NewCode) ? SecretCodes.Generate() : SecretCodes.Validate(request.NewCode);

        var family = await db.Families.FirstAsync(f => f.Id == familyId, ct);
        family.SetOwnerCode(SecretCodes.Hash(code));
        await db.SaveChangesAsync(ct);

        return new ChangeCodeResult(code, actor.Grant with { Stamp = family.OwnerCodeStamp });
    }
}
