using FamilyTree.Application.Abstractions;
using FamilyTree.Application.Access;
using FamilyTree.Application.Contracts;
using FamilyTree.Domain;
using Microsoft.EntityFrameworkCore;

namespace FamilyTree.Application.Services;

/// <summary>Writes and reads a family's history ("who did what, when").</summary>
public class AuditTrail(IFamilyTreeDbContext db, EditorGuard guard)
{
    /// <summary>Adds a line; it is saved with the change it describes.</summary>
    public void Write(Guid familyId, string actor, string action, string summary, Guid? personId = null, string? actorPhone = null) =>
        db.AuditEntries.Add(AuditEntry.Of(familyId, actor, action, summary, personId, actorPhone));

    /// <summary>Newest first. A branch manager sees the lines about people in his branches.</summary>
    public async Task<IReadOnlyList<AuditEntryDto>> GetAsync(Guid familyId, int take, CancellationToken ct)
    {
        var actor = await guard.RequireEditorAsync(familyId, null, ct);
        take = Math.Clamp(take, 1, 1000);
        var query = db.AuditEntries.AsNoTracking().Where(a => a.FamilyId == familyId).OrderByDescending(a => a.At);

        if (actor.IsOwner)
            return await query.Take(take).Select(a => ToDto(a)).ToListAsync(ct);

        var heads = await guard.BranchHeadsAsync(actor.Grant, ct);
        var nodes = await db.NodesAsync(familyId, ct, includeDeleted: true);
        var entries = await query.Where(a => a.PersonId != null).Take(take * 5).ToListAsync(ct);
        return entries
            .Where(a => heads.Any(h => Lineage.IsSelfOrDescendantOf(a.PersonId!.Value, h, nodes)))
            .Take(take)
            .Select(ToDto)
            .ToList();
    }

    private static AuditEntryDto ToDto(AuditEntry a) => new(a.Id, a.At, a.Actor, a.ActorPhone, a.Action, a.Summary, a.PersonId);
}
