using FamilyTree.Application.Abstractions;
using FamilyTree.Application.Access;
using FamilyTree.Application.Contracts;
using FamilyTree.Domain;
using Microsoft.EntityFrameworkCore;

namespace FamilyTree.Tests;

/// <summary>Phase 2, task 3: requests, suggestions, e-mails and the history.</summary>
public class RequestTests : IDisposable
{
    private readonly TestDb _db = new();
    private readonly FakeAccess _access = new();
    private static readonly CancellationToken Ct = CancellationToken.None;
    private const string Site = "https://tree.example.com";

    public void Dispose() => _db.Dispose();

    private sealed record Tree(Guid FamilyId, AccessGrant Owner, Guid Mahmoud, Guid Sayed, Guid Ahmed, Guid Taqi);

    /// <summary>
    /// عبد الباسط ├ محمود ← سيد ← أحمد  └ تقي.  محمود is manager of his branch (mahmoud@example.com).
    /// The caller is a visitor afterwards.
    /// </summary>
    private async Task<(Tree Tree, AccessGrant Manager)> SeedAsync()
    {
        var created = await _db.Families(_access).CreateAsync(
            new CreateFamilyRequest("خلف", "سوهاج", ["عبد الباسط", "محمود", "سيد", "أحمد"], "owner@example.com"), Ct);
        _access.Grant = created.Grant;
        await using var db = _db.NewContext();
        var root = await db.Persons.SingleAsync(p => p.FatherId == null);
        var taqi = await _db.Persons(_access).AddSonAsync(new AddSonRequest(root.Id, "تقي", null, null, null), Ct);
        var mahmoud = await db.Persons.SingleAsync(p => p.Name == "محمود");
        var sayed = await db.Persons.SingleAsync(p => p.Name == "سيد");
        var added = await _db.Managers(_access).AddAsync(created.Family.Id, new AddManagerRequest(mahmoud.Id, "mahmoud@example.com"), Ct);

        _access.Grant = null;
        var manager = await _db.Access(_access).UnlockAsync(created.Family.Id, new UnlockRequest(added.Code), Ct);
        return (new Tree(created.Family.Id, created.Grant, mahmoud.Id, sayed.Id, created.PersonId, taqi.Id), manager);
    }

    private AccessGrant MemberAhmed(Tree t) => new(t.FamilyId, AccessRole.Member, 0, t.Ahmed, null, "أحمد سيد محمود عبد الباسط");

    [Fact]
    public async Task A_member_asks_to_add_a_son_and_the_owner_and_branch_manager_are_emailed()
    {
        var (t, _) = await SeedAsync();
        _access.Grant = MemberAhmed(t);

        var request = await _db.Requests(_access).CreateAsync(t.FamilyId, new CreateChangeRequest(
            ChangeRequestType.AddSon, t.Ahmed, RequesterPhone: "01012345678",
            Name: "يوسف", BirthDate: new DateOnly(2024, 3, 1)), Site, Ct);

        Assert.Equal(ChangeRequestStatus.Pending, request.Status);
        Assert.Equal("أحمد سيد محمود عبد الباسط", request.RequesterName);
        Assert.True(request.IsFamilyMember);

        var email = Assert.Single(_db.Emails.Sent);
        Assert.Equal(["owner@example.com", "mahmoud@example.com"], email.To);
        Assert.Contains("طلب إضافة ابن", email.Subject);
        Assert.Contains("أحمد سيد محمود عبد الباسط", email.Body);
        Assert.Contains("يوسف", email.Body);
        Assert.Contains("2024-03-01", email.Body);
        Assert.Contains("01012345678", email.Body);
        Assert.Contains($"{Site}/families/{t.FamilyId}/manage?tab=requests", email.Body);

        // nothing changes until someone approves
        Assert.DoesNotContain((await _db.Families(_access).GetTreeAsync(t.FamilyId, Ct)).Persons, p => p.Name == "يوسف");
    }

    [Fact]
    public async Task A_request_outside_a_managers_branches_goes_to_the_owner_only()
    {
        var (t, _) = await SeedAsync();
        await _db.Requests(_access).CreateAsync(t.FamilyId, new CreateChangeRequest(
            ChangeRequestType.Edit, t.Taqi, RequesterPhone: "01000000001", RequesterName: "زائر", Name: "تقى", BirthOrder: 2), Site, Ct);

        Assert.Equal(["owner@example.com"], Assert.Single(_db.Emails.Sent).To);
    }

    [Fact]
    public async Task A_visitor_sends_a_suggestion_marked_as_from_outside_the_family()
    {
        var (t, _) = await SeedAsync();

        var request = await _db.Requests(_access).CreateAsync(t.FamilyId, new CreateChangeRequest(
            ChangeRequestType.Edit, t.Sayed, RequesterPhone: "+20 100 000 0002", RequesterName: "حسن علي",
            Name: "سيد", BirthOrder: 1, BirthDate: new DateOnly(1955, 1, 1)), Site, Ct);

        Assert.False(request.IsFamilyMember);
        var email = Assert.Single(_db.Emails.Sent);
        Assert.Contains("اقتراح", email.Subject);
        Assert.Contains("من خارج العائلة", email.Body);
        Assert.Contains("حسن علي", email.Body);
        Assert.Contains("1955-01-01", email.Body);
        Assert.Contains("+201000000002", email.Body);
    }

    [Fact]
    public async Task The_requester_phone_and_name_are_required()
    {
        var (t, _) = await SeedAsync();
        await Assert.ThrowsAsync<DomainException>(() => _db.Requests(_access).CreateAsync(t.FamilyId,
            new CreateChangeRequest(ChangeRequestType.Delete, t.Taqi, RequesterPhone: "", RequesterName: "حسن"), Site, Ct));
        await Assert.ThrowsAsync<DomainException>(() => _db.Requests(_access).CreateAsync(t.FamilyId,
            new CreateChangeRequest(ChangeRequestType.Delete, t.Taqi, RequesterPhone: "01000000003"), Site, Ct));
        Assert.Empty(_db.Emails.Sent);
    }

    [Fact]
    public async Task The_branch_manager_approves_and_the_son_is_added()
    {
        var (t, manager) = await SeedAsync();
        _access.Grant = MemberAhmed(t);
        var request = await _db.Requests(_access).CreateAsync(t.FamilyId, new CreateChangeRequest(
            ChangeRequestType.AddSon, t.Ahmed, RequesterPhone: "01012345678", Name: "يوسف",
            BirthDate: new DateOnly(2024, 3, 1), Phone: "01099999999"), Site, Ct);

        _access.Grant = manager;
        var pending = await _db.Requests(_access).ListAsync(t.FamilyId, ChangeRequestStatus.Pending, Ct);
        Assert.Equal(request.Id, Assert.Single(pending).Id);

        var approved = await _db.Requests(_access).ApproveAsync(request.Id, new DecideRequest("مبروك"), Ct);
        Assert.Equal(ChangeRequestStatus.Approved, approved.Status);
        Assert.Equal("مدير الفرع محمود عبد الباسط", approved.DecidedBy);

        var yousef = (await _db.Families(_access).GetTreeAsync(t.FamilyId, Ct)).Persons.Single(p => p.Name == "يوسف");
        Assert.Equal(t.Ahmed, yousef.FatherId);
        Assert.Equal(new DateOnly(2024, 3, 1), yousef.BirthDate);
        Assert.Equal("01099999999", yousef.Phone);

        await Assert.ThrowsAsync<DomainException>(() => _db.Requests(_access).ApproveAsync(request.Id, new DecideRequest(null), Ct));
    }

    [Fact]
    public async Task A_manager_cannot_decide_requests_outside_his_branches_but_the_owner_can()
    {
        var (t, manager) = await SeedAsync();
        var request = await _db.Requests(_access).CreateAsync(t.FamilyId, new CreateChangeRequest(
            ChangeRequestType.Delete, t.Taqi, RequesterPhone: "01000000004", RequesterName: "زائر"), Site, Ct);

        _access.Grant = manager;
        Assert.Empty(await _db.Requests(_access).ListAsync(t.FamilyId, null, Ct));
        await Assert.ThrowsAsync<AccessDeniedException>(() => _db.Requests(_access).ApproveAsync(request.Id, new DecideRequest(null), Ct));

        _access.Grant = null;
        await Assert.ThrowsAsync<AccessDeniedException>(() => _db.Requests(_access).ListAsync(t.FamilyId, null, Ct));

        _access.Grant = t.Owner;
        await _db.Requests(_access).ApproveAsync(request.Id, new DecideRequest(null), Ct);
        Assert.DoesNotContain((await _db.Families(_access).GetTreeAsync(t.FamilyId, Ct)).Persons, p => p.Id == t.Taqi);
        Assert.Contains(await _db.Persons(_access).GetDeletedAsync(t.FamilyId, Ct), d => d.Id == t.Taqi); // soft
    }

    [Fact]
    public async Task Approving_an_edit_keeps_the_old_values_and_rejecting_changes_nothing()
    {
        var (t, _) = await SeedAsync();
        var edit = await _db.Requests(_access).CreateAsync(t.FamilyId, new CreateChangeRequest(
            ChangeRequestType.Edit, t.Sayed, RequesterPhone: "01000000005", RequesterName: "حسن",
            Name: "سيد", BirthOrder: 1, BirthDate: new DateOnly(1950, 6, 1), Phone: "01011112222"), Site, Ct);
        var rename = await _db.Requests(_access).CreateAsync(t.FamilyId, new CreateChangeRequest(
            ChangeRequestType.Edit, t.Sayed, RequesterPhone: "01000000005", RequesterName: "حسن", Name: "سعيد", BirthOrder: 1), Site, Ct);

        _access.Grant = t.Owner;
        await _db.Requests(_access).ApproveAsync(edit.Id, new DecideRequest(null), Ct);
        var rejected = await _db.Requests(_access).RejectAsync(rename.Id, new DecideRequest("الاسم صح"), Ct);
        Assert.Equal("الاسم صح", rejected.DecisionNote);

        var sayed = (await _db.Families(_access).GetTreeAsync(t.FamilyId, Ct)).Persons.Single(p => p.Id == t.Sayed);
        Assert.Equal("سيد", sayed.Name);
        Assert.Equal(new DateOnly(1950, 6, 1), sayed.BirthDate);
        var version = Assert.Single(await _db.Persons(_access).GetVersionsAsync(t.Sayed, Ct));
        Assert.Null(version.BirthDate);
        Assert.Contains("موافقة على طلب حسن", version.ChangedBy);
    }

    [Fact]
    public async Task Someone_not_in_the_tree_can_ask_to_add_his_whole_chain()
    {
        var (t, _) = await SeedAsync();
        // علي ابن حسن ابن سيد: neither is in the tree yet
        var request = await _db.Requests(_access).CreateAsync(t.FamilyId, new CreateChangeRequest(
            ChangeRequestType.AddSon, t.Sayed, RequesterPhone: "01000000006", RequesterName: "علي حسن سيد محمود",
            ClaimsFamilyMember: true, Names: ["حسن", "علي"]), Site, Ct);
        Assert.True(request.IsFamilyMember);
        Assert.False(request.RequesterInTree);
        Assert.Contains("بيقول إنه من العيلة", _db.Emails.Sent.Single().Body);

        _access.Grant = t.Owner;
        await _db.Requests(_access).ApproveAsync(request.Id, new DecideRequest(null), Ct);
        var persons = (await _db.Families(_access).GetTreeAsync(t.FamilyId, Ct)).Persons;
        var hassan = persons.Single(p => p.Name == "حسن");
        Assert.Equal(t.Sayed, hassan.FatherId);
        Assert.Equal(hassan.Id, persons.Single(p => p.Name == "علي").FatherId);
    }

    [Fact]
    public async Task Every_change_is_written_to_the_history()
    {
        var (t, manager) = await SeedAsync();
        _access.Grant = manager;
        await _db.Persons(_access).UpdateAsync(t.Sayed, new UpdatePersonRequest("سيد", 1, new DateOnly(1950, 1, 1), null), Ct);
        _access.Grant = null;
        await _db.Requests(_access).CreateAsync(t.FamilyId, new CreateChangeRequest(
            ChangeRequestType.Delete, t.Taqi, RequesterPhone: "01000000007", RequesterName: "زائر"), Site, Ct);

        _access.Grant = t.Owner;
        var history = await _db.Audit(_access).GetAsync(t.FamilyId, 100, Ct);
        Assert.Contains(history, a => a.Action == "CreateTree");
        Assert.Contains(history, a => a.Action == "AddSon" && a.Summary.Contains("تقي"));
        Assert.Contains(history, a => a.Action == "AddManager" && a.Summary.Contains("محمود عبد الباسط"));
        var edit = history.Single(a => a.Action == "Edit");
        Assert.Equal("مدير الفرع محمود عبد الباسط", edit.Actor);
        Assert.Contains("الميلاد: — ← 1950-01-01", edit.Summary);
        var asked = history.Single(a => a.Action == "RequestCreated");
        Assert.Equal("01000000007", asked.ActorPhone);
        Assert.Contains("اقتراح", asked.Summary);

        // the manager only sees lines about his branch
        _access.Grant = manager;
        var his = await _db.Audit(_access).GetAsync(t.FamilyId, 100, Ct);
        Assert.Contains(his, a => a.Action == "Edit");
        Assert.DoesNotContain(his, a => a.Action == "RequestCreated");
    }
}
