using FamilyTree.Application.Abstractions;
using FamilyTree.Domain;
using Microsoft.EntityFrameworkCore;

namespace FamilyTree.Application.Access;

/// <summary>Who is making a change, as written in the history.</summary>
public record Actor(string Name, AccessGrant Grant);

/// <summary>Checks that the current caller may change the tree, and says who he is.</summary>
public class EditorGuard(IFamilyTreeDbContext db, ICurrentAccess access)
{
    /// <summary>Owner of the family, or (task 2) the manager of the branch that holds <paramref name="personId"/>.</summary>
    public async Task<Actor> RequireEditorAsync(Guid familyId, Guid? personId, CancellationToken ct)
    {
        var grant = await ValidGrantAsync(familyId, ct);
        return grant.Role switch
        {
            AccessRole.Owner => new Actor("صاحب الشجرة", grant),
            _ => throw AccessDeniedException.CodeRequired(),
        };
    }

    public async Task<Actor> RequireOwnerAsync(Guid familyId, CancellationToken ct)
    {
        var grant = await ValidGrantAsync(familyId, ct);
        if (grant.Role != AccessRole.Owner) throw AccessDeniedException.OwnerOnly();
        return new Actor("صاحب الشجرة", grant);
    }

    /// <summary>An owner or manager grant for this family whose code hasn't changed since.</summary>
    private async Task<AccessGrant> ValidGrantAsync(Guid familyId, CancellationToken ct)
    {
        var grant = access.Grant;
        if (grant is null || grant.FamilyId != familyId || grant.Role == AccessRole.Member)
            throw AccessDeniedException.CodeRequired();

        if (grant.Role == AccessRole.Owner)
        {
            var stamp = await db.Families.Where(f => f.Id == familyId).Select(f => (int?)f.OwnerCodeStamp).FirstOrDefaultAsync(ct)
                        ?? throw NotFoundException.Family();
            if (stamp != grant.Stamp) throw AccessDeniedException.Expired();
        }
        return grant;
    }
}
