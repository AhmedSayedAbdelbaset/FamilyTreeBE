using FamilyTree.Application.Abstractions;
using FamilyTree.Application.Access;
using FamilyTree.Application.Contracts;
using FamilyTree.Application.Services;
using FamilyTree.Domain;
using Microsoft.EntityFrameworkCore;

namespace FamilyTree.Application.Requests;

/// <summary>
/// Requests (from family members) and suggestions (from visitors) to add, edit or delete people.
/// They are e-mailed to the tree owner and to the managers of the branch; either of them approves.
/// </summary>
public class RequestService(
    IFamilyTreeDbContext db,
    ICurrentAccess access,
    EditorGuard guard,
    PersonService persons,
    AuditTrail audit,
    RequestNotifier notifier)
{
    /// <param name="siteUrl">Used for the link in the e-mail, e.g. "https://x.runasp.net".</param>
    public async Task<ChangeRequestDto> CreateAsync(Guid familyId, CreateChangeRequest request, string siteUrl, CancellationToken ct)
    {
        var target = await db.Persons.AsNoTracking().FirstOrDefaultAsync(p => p.Id == request.TargetPersonId && p.FamilyId == familyId, ct)
                     ?? throw NotFoundException.Person();

        var grant = access.Grant;
        Requester requester;
        if (grant is not null && grant.FamilyId == familyId && grant.Role != AccessRole.Owner)
            requester = new Requester(grant.Name, request.RequesterPhone, grant.PersonId, IsFamilyMember: true);
        else if (request.RequesterPersonId is { } me)
        {
            // "أنا فلان": he picked himself from the tree.
            var picked = await db.Persons.AsNoTracking().AnyAsync(p => p.Id == me && p.FamilyId == familyId, ct)
                ? me : throw new DomainException("الاسم اللي اخترته مش في الشجرة دي.");
            var all = await db.NodesAsync(familyId, ct, includeDeleted: false);
            requester = new Requester(Lineage.FullName(picked, all), request.RequesterPhone, picked, IsFamilyMember: true);
        }
        else
            requester = new Requester(request.RequesterName ?? string.Empty, request.RequesterPhone, null, request.ClaimsFamilyMember);

        var change = request.Type switch
        {
            ChangeRequestType.AddSon => ChangeRequest.AddSon(familyId, target.Id,
                request.Names is { Count: > 0 } names ? names : string.IsNullOrWhiteSpace(request.Name) ? [] : [request.Name!],
                request.BirthDate, request.Phone, requester, request.Note, request.Job),
            ChangeRequestType.Edit => ChangeRequest.Edit(familyId, target.Id, request.Name ?? target.Name,
                target.FatherId is null ? 1 : request.BirthOrder ?? target.BirthOrder,
                request.BirthDate, request.DeathDate, request.Phone, requester, request.Note, request.Job),
            ChangeRequestType.Delete => target.FatherId is null
                ? throw new DomainException("مينفعش تطلب حذف أول الشجرة.")
                : ChangeRequest.Delete(familyId, target.Id, requester, request.Note),
            _ => throw new DomainException("نوع الطلب مش معروف."),
        };

        db.ChangeRequests.Add(change);
        var nodes = await db.NodesAsync(familyId, ct, includeDeleted: true);
        var targetName = Lineage.FullName(target.Id, nodes);
        audit.Write(familyId, change.RequesterName, "RequestCreated",
            $"{(change.IsFamilyMember ? "طلب" : "اقتراح")}: {RequestText.Describe(change, targetName)}", target.Id, change.RequesterPhone);
        await db.SaveChangesAsync(ct);

        await notifier.NotifyAsync(change, target, targetName, siteUrl, ct);
        return ToDto(change, nodes, target);
    }

    /// <summary>Requests the caller may decide on: all for the owner, his branches for a manager.</summary>
    public async Task<IReadOnlyList<ChangeRequestDto>> ListAsync(Guid familyId, ChangeRequestStatus? status, CancellationToken ct)
    {
        var actor = await guard.RequireEditorAsync(familyId, null, ct);
        var query = db.ChangeRequests.AsNoTracking().Where(r => r.FamilyId == familyId);
        if (status is { } s) query = query.Where(r => r.Status == s);
        var requests = await query.OrderByDescending(r => r.CreatedAt).Take(300).ToListAsync(ct);

        var nodes = await db.NodesAsync(familyId, ct, includeDeleted: true);
        var heads = await guard.BranchHeadsAsync(actor.Grant, ct);
        var targetIds = requests.Select(r => r.TargetPersonId).Distinct().ToList();
        var current = await db.Persons.IgnoreQueryFilters().AsNoTracking()
            .Where(p => targetIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, ct);

        return requests
            .Where(r => actor.IsOwner || heads.Any(h => Lineage.IsSelfOrDescendantOf(r.TargetPersonId, h, nodes)))
            .Select(r => ToDto(r, nodes, current.GetValueOrDefault(r.TargetPersonId)))
            .ToList();
    }

    /// <summary>Applies the request as if the approver made the change himself.</summary>
    public async Task<ChangeRequestDto> ApproveAsync(Guid requestId, DecideRequest decision, CancellationToken ct)
    {
        var request = await FindAsync(requestId, ct);
        var actor = await guard.RequireEditorAsync(request.FamilyId, request.TargetPersonId, ct);
        var target = await db.Persons.FirstOrDefaultAsync(p => p.Id == request.TargetPersonId, ct)
                     ?? throw new DomainException("الشخص اللي الطلب عليه اتحذف. ارفض الطلب أو رجّعه الأول.");

        var changedBy = $"{actor.Name} (موافقة على طلب {request.RequesterName})";
        var targetName = await persons.FullNameAsync(target, ct);
        switch (request.Type)
        {
            case ChangeRequestType.AddSon:
                await persons.AddLineageCoreAsync(target, request.NameList, request.BirthDate, request.Phone, ct, request.Job);
                break;
            case ChangeRequestType.Edit:
                await persons.UpdateCoreAsync(target, new UpdatePersonRequest(
                    request.Names!, request.BirthOrder ?? target.BirthOrder, request.BirthDate, request.DeathDate, request.Phone, request.Job), changedBy, ct);
                break;
            case ChangeRequestType.Delete:
                if (!actor.IsOwner && (await guard.BranchHeadsAsync(actor.Grant, ct)).Contains(target.Id))
                    throw new DomainException("مينفعش تحذف رأس فرع إنت مسؤول عنه. صاحب الشجرة بس يقدر.");
                await persons.DeleteCoreAsync(target, changedBy, ct);
                break;
        }

        request.Approve(actor.Name, decision.Note);
        audit.Write(request.FamilyId, actor.Name, "RequestApproved",
            $"وافق على طلب {request.RequesterName} ({request.RequesterPhone}): {RequestText.Describe(request, targetName)}", target.Id);
        await db.SaveChangesAsync(ct);
        return ToDto(request, await db.NodesAsync(request.FamilyId, ct, includeDeleted: true), target);
    }

    public async Task<ChangeRequestDto> RejectAsync(Guid requestId, DecideRequest decision, CancellationToken ct)
    {
        var request = await FindAsync(requestId, ct);
        var actor = await guard.RequireEditorAsync(request.FamilyId, request.TargetPersonId, ct);
        var nodes = await db.NodesAsync(request.FamilyId, ct, includeDeleted: true);

        request.Reject(actor.Name, decision.Note);
        audit.Write(request.FamilyId, actor.Name, "RequestRejected",
            $"رفض طلب {request.RequesterName}: {RequestText.Describe(request, Lineage.FullName(request.TargetPersonId, nodes))}",
            request.TargetPersonId);
        await db.SaveChangesAsync(ct);
        return ToDto(request, nodes, null);
    }

    private async Task<ChangeRequest> FindAsync(Guid id, CancellationToken ct) =>
        await db.ChangeRequests.FirstOrDefaultAsync(r => r.Id == id, ct) ?? throw new NotFoundException("الطلب ده مش موجود.");

    private static ChangeRequestDto ToDto(ChangeRequest r, IReadOnlyDictionary<Guid, Lineage.Node> nodes, Person? current) =>
        new(r.Id, r.Type, r.Status, r.TargetPersonId, Lineage.FullName(r.TargetPersonId, nodes), r.NameList,
            r.BirthOrder, r.BirthDate, r.DeathDate, r.Phone, r.Note, r.RequesterName, r.RequesterPhone,
            r.IsFamilyMember, r.RequesterPersonId is not null, r.CreatedAt, r.DecidedAt, r.DecidedBy, r.DecisionNote,
            current is null || current.IsDeleted ? null : current.ToDto(), r.Job);
}

/// <summary>Arabic one-line descriptions of requests, shared by the history and the e-mails.</summary>
internal static class RequestText
{
    public static string Describe(ChangeRequest r, string targetName) => r.Type switch
    {
        ChangeRequestType.AddSon => $"إضافة {string.Join(" ← ", r.NameList)} تحت {targetName}",
        ChangeRequestType.Edit => $"تعديل بيانات {targetName}",
        ChangeRequestType.Delete => $"حذف {targetName}",
        _ => targetName,
    };

    public static string TypeLabel(ChangeRequestType type) => type switch
    {
        ChangeRequestType.AddSon => "إضافة ابن",
        ChangeRequestType.Edit => "تعديل بيانات",
        ChangeRequestType.Delete => "حذف",
        _ => "",
    };
}
