using FamilyTree.Application.Abstractions;
using FamilyTree.Application.Contracts;
using FamilyTree.Application.Services;
using FamilyTree.Domain;
using Microsoft.EntityFrameworkCore;

namespace FamilyTree.Application.Access;

/// <summary>
/// The owner names branch managers. Each has his own code, which works on the branches he
/// was given: his own by default, and e.g. his father's or grandfather's if the owner adds them.
/// </summary>
public class ManagerService(IFamilyTreeDbContext db, EditorGuard guard, AccessService access, AuditTrail audit)
{
    public async Task<IReadOnlyList<BranchManagerDto>> ListAsync(Guid familyId, CancellationToken ct)
    {
        await guard.RequireOwnerAsync(familyId, ct);
        var nodes = await db.NodesAsync(familyId, ct, includeDeleted: true);
        var managers = await db.BranchManagers.AsNoTracking()
            .Where(m => m.FamilyId == familyId && m.RemovedAt == null)
            .OrderBy(m => m.CreatedAt)
            .ToListAsync(ct);
        return managers.Select(m => ToDto(m, nodes)).ToList();
    }

    public async Task<ManagerCodeResult> AddAsync(Guid familyId, AddManagerRequest request, CancellationToken ct)
    {
        await guard.RequireOwnerAsync(familyId, ct);
        var nodes = await db.NodesAsync(familyId, ct);
        if (!nodes.ContainsKey(request.PersonId)) throw NotFoundException.Person();
        EnsureInFamily(request.BranchHeadIds, nodes);
        if (await db.BranchManagers.AnyAsync(m => m.PersonId == request.PersonId && m.RemovedAt == null, ct))
            throw new DomainException("الشخص ده مدير فرع بالفعل. عدّل فروعه بدل ما تضيفه تاني.");

        var code = SecretCodes.Generate();
        var manager = BranchManager.Create(familyId, request.PersonId, request.Email, SecretCodes.Hash(code),
            request.BranchHeadIds ?? []);
        db.BranchManagers.Add(manager);
        var dto = ToDto(manager, nodes);
        audit.Write(familyId, "صاحب الشجرة", "AddManager",
            $"خلّى {dto.FullName} مدير فرع على: {string.Join("، ", dto.Branches.Select(b => "فرع " + b.FullName))}", manager.PersonId);
        await db.SaveChangesAsync(ct);

        return new ManagerCodeResult(dto, code);
    }

    /// <summary>Which branches he manages. Empty = only his own.</summary>
    public async Task<BranchManagerDto> SetBranchesAsync(Guid familyId, Guid managerId, SetBranchesRequest request, CancellationToken ct)
    {
        await guard.RequireOwnerAsync(familyId, ct);
        var nodes = await db.NodesAsync(familyId, ct);
        EnsureInFamily(request.BranchHeadIds, nodes);
        var manager = await FindAsync(familyId, managerId, ct);
        manager.SetBranches(request.BranchHeadIds);
        var dto = ToDto(manager, nodes);
        audit.Write(familyId, "صاحب الشجرة", "SetBranches",
            $"غيّر فروع {dto.FullName}: {string.Join("، ", dto.Branches.Select(b => "فرع " + b.FullName))}", manager.PersonId);
        await db.SaveChangesAsync(ct);
        return dto;
    }

    /// <summary>Gives the manager a new random code; the old one stops working right away.</summary>
    public async Task<ManagerCodeResult> ResetCodeAsync(Guid familyId, Guid managerId, CancellationToken ct)
    {
        await guard.RequireOwnerAsync(familyId, ct);
        var manager = await FindAsync(familyId, managerId, ct);
        var code = SecretCodes.Generate();
        await access.EnsureUnusedAsync(familyId, code, ct);
        manager.SetCode(SecretCodes.Hash(code));
        var dto = ToDto(manager, await db.NodesAsync(familyId, ct, includeDeleted: true));
        audit.Write(familyId, "صاحب الشجرة", "ResetManagerCode", $"عمل كود جديد لمدير الفرع {dto.FullName}", manager.PersonId);
        await db.SaveChangesAsync(ct);

        return new ManagerCodeResult(dto, code);
    }

    public async Task<BranchManagerDto> ChangeEmailAsync(Guid familyId, Guid managerId, ChangeEmailRequest request, CancellationToken ct)
    {
        await guard.RequireOwnerAsync(familyId, ct);
        var manager = await FindAsync(familyId, managerId, ct);
        manager.SetEmail(request.Email);
        audit.Write(familyId, "صاحب الشجرة", "ChangeManagerEmail", "غيّر إيميل مدير فرع", manager.PersonId);
        await db.SaveChangesAsync(ct);
        return ToDto(manager, await db.NodesAsync(familyId, ct, includeDeleted: true));
    }

    public async Task RemoveAsync(Guid familyId, Guid managerId, CancellationToken ct)
    {
        await guard.RequireOwnerAsync(familyId, ct);
        var manager = await FindAsync(familyId, managerId, ct);
        manager.Remove();
        var name = Lineage.FullName(manager.PersonId, await db.NodesAsync(familyId, ct, includeDeleted: true));
        audit.Write(familyId, "صاحب الشجرة", "RemoveManager", $"شال {name} من إدارة الفروع", manager.PersonId);
        await db.SaveChangesAsync(ct);
    }

    private static void EnsureInFamily(IReadOnlyList<Guid>? heads, IReadOnlyDictionary<Guid, Lineage.Node> nodes)
    {
        if (heads is not null && heads.Any(h => !nodes.ContainsKey(h)))
            throw new DomainException("فيه فرع مختار مش من الشجرة دي.");
    }

    private async Task<BranchManager> FindAsync(Guid familyId, Guid managerId, CancellationToken ct) =>
        await db.BranchManagers.FirstOrDefaultAsync(m => m.Id == managerId && m.FamilyId == familyId && m.RemovedAt == null, ct)
        ?? throw new NotFoundException("مدير الفرع ده مش موجود.");

    private static BranchManagerDto ToDto(BranchManager m, IReadOnlyDictionary<Guid, Lineage.Node> nodes) =>
        new(m.Id, m.PersonId, Lineage.FullName(m.PersonId, nodes), m.Email, m.CreatedAt,
            m.Branches.Select(b => new BranchDto(b.HeadPersonId, Lineage.FullName(b.HeadPersonId, nodes))).ToList());
}
