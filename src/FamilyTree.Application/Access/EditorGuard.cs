using FamilyTree.Application.Abstractions;
using FamilyTree.Application.Services;
using FamilyTree.Domain;
using Microsoft.EntityFrameworkCore;

namespace FamilyTree.Application.Access;

/// <summary>Who is making a change, as written in the history.</summary>
public record Actor(string Name, AccessGrant Grant)
{
    public bool IsOwner => Grant.Role == AccessRole.Owner;
}

/// <summary>Checks that the current caller may change the tree, and says who he is.</summary>
public class EditorGuard(IFamilyTreeDbContext db, ICurrentAccess access)
{
    /// <summary>
    /// The owner of the family, or the manager of the branch that holds <paramref name="personId"/>.
    /// A null person means "somewhere in the tree" (lists that the caller then filters to his branch).
    /// </summary>
    public async Task<Actor> RequireEditorAsync(Guid familyId, Guid? personId, CancellationToken ct)
    {
        var grant = await ValidGrantAsync(familyId, ct);
        if (grant.Role == AccessRole.Owner) return new Actor("صاحب الشجرة", grant);

        if (personId is { } id && !await InBranchAsync(grant, id, ct)) throw AccessDeniedException.OutsideBranch();
        return new Actor($"مدير الفرع {grant.Name}", grant);
    }

    public async Task<Actor> RequireOwnerAsync(Guid familyId, CancellationToken ct)
    {
        var grant = await ValidGrantAsync(familyId, ct);
        if (grant.Role != AccessRole.Owner) throw AccessDeniedException.OwnerOnly();
        return new Actor("صاحب الشجرة", grant);
    }

    /// <summary>True when <paramref name="personId"/> is in one of the manager's branches (a head or his descendant).</summary>
    public async Task<bool> InBranchAsync(AccessGrant grant, Guid personId, CancellationToken ct)
    {
        if (grant.Role == AccessRole.Owner) return true;
        var heads = await BranchHeadsAsync(grant, ct);
        var nodes = await db.NodesAsync(grant.FamilyId, ct, includeDeleted: true);
        return heads.Any(head => Lineage.IsSelfOrDescendantOf(personId, head, nodes));
    }

    /// <summary>Heads of the branches a manager looks after (empty for anyone else).</summary>
    public async Task<IReadOnlyList<Guid>> BranchHeadsAsync(AccessGrant grant, CancellationToken ct) =>
        grant.Role != AccessRole.Manager
            ? []
            : await db.Set<ManagedBranch>().AsNoTracking()
                .Where(b => b.ManagerId == grant.ManagerId)
                .Select(b => b.HeadPersonId)
                .ToListAsync(ct);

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
        else
        {
            var manager = await db.BranchManagers.AsNoTracking()
                .FirstOrDefaultAsync(m => m.Id == grant.ManagerId && m.FamilyId == familyId, ct);
            if (manager is null || !manager.IsActive || manager.CodeStamp != grant.Stamp)
                throw AccessDeniedException.Expired();
        }
        return grant;
    }
}
