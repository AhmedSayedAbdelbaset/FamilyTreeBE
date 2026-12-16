using System.Net;
using System.Text;
using FamilyTree.Application.Abstractions;
using FamilyTree.Application.Services;
using FamilyTree.Domain;
using Microsoft.EntityFrameworkCore;

namespace FamilyTree.Application.Requests;

/// <summary>E-mails a new request to the tree owner and to the managers of the branch it touches.</summary>
public class RequestNotifier(IFamilyTreeDbContext db, IEmailSender email)
{
    public async Task NotifyAsync(ChangeRequest request, Person target, string targetName, string siteUrl, CancellationToken ct)
    {
        var recipients = await RecipientsAsync(request.FamilyId, target.Id, ct);
        if (recipients.Count == 0) return;

        var family = await db.Families.AsNoTracking().FirstAsync(f => f.Id == request.FamilyId, ct);
        var kind = request.IsFamilyMember ? "طلب" : "اقتراح";
        var subject = $"{kind} {RequestText.TypeLabel(request.Type)} في شجرة عائلة {family.Name}";
        var link = $"{siteUrl.TrimEnd('/')}/families/{family.Id}/manage?tab=requests";

        await email.SendAsync(recipients, subject, Body(request, target, targetName, family.Name, link), ct);
    }

    /// <summary>The owner, plus every active manager one of whose branches holds the target.</summary>
    internal async Task<List<string>> RecipientsAsync(Guid familyId, Guid targetId, CancellationToken ct)
    {
        var result = new List<string>();
        var owner = await db.Families.Where(f => f.Id == familyId).Select(f => f.OwnerEmail).FirstOrDefaultAsync(ct);
        if (!string.IsNullOrEmpty(owner)) result.Add(owner);

        var managers = await db.BranchManagers.AsNoTracking()
            .Where(m => m.FamilyId == familyId && m.RemovedAt == null)
            .ToListAsync(ct);
        if (managers.Count > 0)
        {
            var nodes = await db.NodesAsync(familyId, ct, includeDeleted: true);
            result.AddRange(managers
                .Where(m => m.Branches.Any(b => Lineage.IsSelfOrDescendantOf(targetId, b.HeadPersonId, nodes)))
                .Select(m => m.Email));
        }
        return result.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static string Body(ChangeRequest r, Person target, string targetName, string familyName, string link)
    {
        static string E(string? s) => WebUtility.HtmlEncode(s ?? "");
        static string D(DateOnly? d) => d?.ToString("yyyy-MM-dd") ?? "—";

        var who = r.IsFamilyMember
            ? r.RequesterPersonId is not null
                ? $"<strong>{E(r.RequesterName)}</strong> من العيلة"
                : $"<strong>{E(r.RequesterName)}</strong> (بيقول إنه من العيلة ومش متسجل في الشجرة)"
            : $"اقتراح من شخص <strong>من خارج العائلة</strong>: <strong>{E(r.RequesterName)}</strong>";

        var rows = new List<(string Label, string Value)>();
        string action;
        switch (r.Type)
        {
            case ChangeRequestType.AddSon:
                action = r.NameList.Count > 1 ? "طلب إضافة الأسماء دي بالبيانات التالية:" : "طلب إضافة ابن بالبيانات التالية:";
                rows.Add(("تحت", E(targetName)));
                rows.Add((r.NameList.Count > 1 ? "الأسماء (من فوق لتحت)" : "اسم الابن", E(string.Join(" ← ", r.NameList))));
                rows.Add(("تاريخ الميلاد", D(r.BirthDate)));
                if (r.Phone is not null) rows.Add(("رقم تليفونه", E(r.Phone)));
                if (r.Job is not null) rows.Add(("الوظيفة", E(r.Job)));
                break;
            case ChangeRequestType.Edit:
                action = $"طلب تعديل بيانات <strong>{E(targetName)}</strong>:";
                void Change(string label, string? from, string? to)
                {
                    if ((from ?? "") != (to ?? "")) rows.Add((label, $"{E(from ?? "—")} ← <strong>{E(to ?? "—")}</strong>"));
                }
                Change("الاسم", target.Name, r.Names);
                Change("الترتيب بين إخواته", target.BirthOrder.ToString(), r.BirthOrder?.ToString());
                Change("تاريخ الميلاد", D(target.BirthDate), D(r.BirthDate));
                Change("تاريخ الوفاة", D(target.DeathDate), D(r.DeathDate));
                Change("رقم التليفون", target.Phone, r.Phone);
                Change("الوظيفة", target.Job, r.Job);
                if (rows.Count == 0) rows.Add(("التغيير", "نفس البيانات الحالية"));
                break;
            default:
                action = $"طلب حذف <strong>{E(targetName)}</strong> من الشجرة.";
                break;
        }

        rows.Add(("رقم تليفون صاحب الطلب", E(r.RequesterPhone)));
        if (r.Note is not null) rows.Add(("ملاحظة", E(r.Note)));

        var sb = new StringBuilder();
        sb.Append("<div dir=\"rtl\" style=\"font-family:Tahoma,Arial,sans-serif;font-size:15px;line-height:1.8;color:#2b2620\">");
        sb.Append($"<h2 style=\"color:#2f6b4f;margin:0 0 8px\">🌳 شجرة عائلة {E(familyName)}</h2>");
        sb.Append($"<p>{who} {action}</p>");
        sb.Append("<table style=\"border-collapse:collapse\">");
        foreach (var (label, value) in rows)
            sb.Append($"<tr><td style=\"padding:4px 10px;color:#7a6f62;white-space:nowrap\">{label}</td><td style=\"padding:4px 10px\">{value}</td></tr>");
        sb.Append("</table>");
        sb.Append($"<p style=\"margin-top:16px\"><a href=\"{E(link)}\" style=\"background:#2f6b4f;color:#fff;padding:8px 16px;border-radius:8px;text-decoration:none\">افتح صفحة الطلبات</a></p>");
        sb.Append("<p style=\"color:#7a6f62;font-size:13px\">هتحتاج الكود السري عشان توافق أو ترفض.</p>");
        sb.Append("</div>");
        return sb.ToString();
    }
}
