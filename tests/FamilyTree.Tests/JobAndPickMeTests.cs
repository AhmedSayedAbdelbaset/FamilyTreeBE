using FamilyTree.Application.Access;
using FamilyTree.Application.Contracts;
using FamilyTree.Domain;
using Microsoft.EntityFrameworkCore;

namespace FamilyTree.Tests;

/// <summary>Optional job per person; "who are you?" when editing: code holders vs. members who send requests.</summary>
public class JobAndPickMeTests : IDisposable
{
    private readonly TestDb _db = new();
    private readonly FakeAccess _access = new();
    private static readonly CancellationToken Ct = CancellationToken.None;
    private const string Site = "https://tree.example.com";

    public void Dispose() => _db.Dispose();

    /// <summary>عبد الباسط ← محمود ← سيد ← أحمد (the owner). Returns the family, the owner code and ids by name.</summary>
    private async Task<(Guid FamilyId, string Code, Dictionary<string, Guid> Ids)> SeedAsync()
    {
        var created = await _db.Families(_access).CreateAsync(
            new CreateFamilyRequest("خلف", "سوهاج", ["عبد الباسط", "محمود", "سيد", "أحمد"], "owner@example.com"), Ct);
        _access.Grant = created.Grant;
        await using var db = _db.NewContext();
        var ids = await db.Persons.ToDictionaryAsync(p => p.Name, p => p.Id);
        return (created.Family.Id, created.Code, ids);
    }

    [Fact]
    public async Task A_son_is_added_with_a_job_and_editing_it_keeps_the_old_one_in_history()
    {
        var (familyId, _, ids) = await SeedAsync();
        var persons = _db.Persons(_access);

        var son = await persons.AddSonAsync(new AddSonRequest(ids["أحمد"], "يوسف", null, null, null, Job: "مهندس"), Ct);
        Assert.Equal("مهندس", son.Job);

        var edited = await persons.UpdateAsync(son.Id, new UpdatePersonRequest("يوسف", 1, null, null, Job: "  دكتور "), Ct);
        Assert.Equal("دكتور", edited.Job);
        var version = Assert.Single(await persons.GetVersionsAsync(son.Id, Ct));
        Assert.Equal("مهندس", version.Job);

        var cleared = await persons.UpdateAsync(son.Id, new UpdatePersonRequest("يوسف", 1, null, null, Job: " "), Ct);
        Assert.Null(cleared.Job);
        Assert.Contains((await _db.Families(_access).GetTreeAsync(familyId, Ct)).Persons, p => p.Name == "يوسف" && p.Job is null);
    }

    [Fact]
    public async Task A_too_long_job_is_refused()
    {
        var (_, _, ids) = await SeedAsync();
        await Assert.ThrowsAsync<DomainException>(() => _db.Persons(_access).AddSonAsync(
            new AddSonRequest(ids["أحمد"], "يوسف", null, null, null, Job: new string('م', Person.JobMaxLength + 1)), Ct));
    }

    [Fact]
    public async Task An_edit_request_with_a_job_is_emailed_and_applied_on_approval()
    {
        var (familyId, _, ids) = await SeedAsync();
        var owner = _access.Grant;
        _access.Grant = null;

        var request = await _db.Requests(_access).CreateAsync(familyId, new CreateChangeRequest(
            ChangeRequestType.Edit, ids["سيد"], RequesterPhone: "01012345678", RequesterPersonId: ids["محمود"],
            Name: "سيد", BirthOrder: 1, Job: "مدرس"), Site, Ct);

        Assert.Equal("مدرس", request.Job);
        Assert.True(request.IsFamilyMember);
        Assert.Equal("محمود عبد الباسط", request.RequesterName);
        Assert.True(request.RequesterInTree);
        var email = Assert.Single(_db.Emails.Sent);
        Assert.Contains("الوظيفة", email.Body);
        Assert.Contains("مدرس", email.Body);

        _access.Grant = owner;
        await _db.Requests(_access).ApproveAsync(request.Id, new DecideRequest(null), Ct);
        var tree = await _db.Families(_access).GetTreeAsync(familyId, Ct);
        Assert.Equal("مدرس", tree.Persons.Single(p => p.Name == "سيد").Job);
    }

    [Fact]
    public async Task An_add_son_request_carries_the_job_to_the_new_son()
    {
        var (familyId, _, ids) = await SeedAsync();
        var owner = _access.Grant;
        _access.Grant = null;

        var request = await _db.Requests(_access).CreateAsync(familyId, new CreateChangeRequest(
            ChangeRequestType.AddSon, ids["أحمد"], RequesterPhone: "01012345678", RequesterName: "زائر",
            Name: "يوسف", Job: "طالب"), Site, Ct);
        Assert.False(request.IsFamilyMember);

        _access.Grant = owner;
        await _db.Requests(_access).ApproveAsync(request.Id, new DecideRequest(null), Ct);
        Assert.Equal("طالب", (await _db.Families(_access).GetTreeAsync(familyId, Ct)).Persons.Single(p => p.Name == "يوسف").Job);
    }

    [Fact]
    public async Task The_tree_lists_the_owner_and_branch_managers_as_code_holders()
    {
        var (familyId, _, ids) = await SeedAsync();
        await _db.Managers(_access).AddAsync(familyId, new AddManagerRequest(ids["محمود"], "m@example.com"), Ct);

        _access.Grant = null;
        var tree = await _db.Families(_access).GetTreeAsync(familyId, Ct);

        Assert.Equal(new[] { ids["أحمد"], ids["محمود"] }.OrderBy(x => x), tree.CodeHolderIds!.OrderBy(x => x));
    }

    [Fact]
    public async Task An_older_tree_learns_who_the_owner_is_when_he_picks_himself_and_enters_the_code()
    {
        var (familyId, code, ids) = await SeedAsync();
        await using (var db = _db.NewContext())
        {
            var family = await db.Families.SingleAsync();
            db.Entry(family).Property(f => f.OwnerPersonId).CurrentValue = null; // as if created before phase 2
            await db.SaveChangesAsync();
        }
        _access.Grant = null;
        Assert.Empty((await _db.Families(_access).GetTreeAsync(familyId, Ct)).CodeHolderIds!);

        var grant = await _db.Access(_access).UnlockAsync(familyId, new UnlockRequest(code, ids["سيد"]), Ct);

        Assert.Equal(AccessRole.Owner, grant.Role);
        Assert.Equal(ids["سيد"], grant.PersonId);
        Assert.Equal([ids["سيد"]], (await _db.Families(_access).GetTreeAsync(familyId, Ct)).CodeHolderIds!);

        // once known, picking someone else doesn't move it
        await _db.Access(_access).UnlockAsync(familyId, new UnlockRequest(code, ids["محمود"]), Ct);
        Assert.Equal([ids["سيد"]], (await _db.Families(_access).GetTreeAsync(familyId, Ct)).CodeHolderIds!);
    }

    [Fact]
    public async Task Picking_himself_gives_member_access_that_shows_phones()
    {
        var (familyId, _, ids) = await SeedAsync();
        await _db.Persons(_access).UpdateAsync(ids["سيد"], new UpdatePersonRequest("سيد", 1, null, null, Phone: "01011112222"), Ct);

        _access.Grant = null;
        Assert.Null((await _db.Families(_access).GetTreeAsync(familyId, Ct)).Persons.Single(p => p.Name == "سيد").Phone);

        _access.Grant = await _db.Access(_access).PickedMemberAsync(familyId, ids["محمود"], Ct);
        Assert.Equal(AccessRole.Member, _access.Grant.Role);
        Assert.Equal("محمود عبد الباسط", _access.Grant.Name);
        Assert.Equal("01011112222", (await _db.Families(_access).GetTreeAsync(familyId, Ct)).Persons.Single(p => p.Name == "سيد").Phone);

        await Assert.ThrowsAsync<DomainException>(() => _db.Access(_access).PickedMemberAsync(familyId, Guid.NewGuid(), Ct));
    }
}
