using FamilyTree.Application.Abstractions;
using FamilyTree.Application.Access;
using FamilyTree.Application.Contracts;
using FamilyTree.Domain;
using Microsoft.EntityFrameworkCore;

namespace FamilyTree.Tests;

/// <summary>Phase 2, task 2: branch managers and their codes.</summary>
public class BranchManagerTests : IDisposable
{
    private readonly TestDb _db = new();
    private readonly FakeAccess _access = new();
    private static readonly CancellationToken Ct = CancellationToken.None;

    public void Dispose() => _db.Dispose();

    private sealed record Tree(Guid FamilyId, AccessGrant Owner, Guid Mahmoud, Guid Sayed, Guid Ahmed, Guid Taqi);

    /// <summary>
    /// عبد الباسط
    ///  ├ محمود ← سيد ← أحمد
    ///  └ تقي
    /// </summary>
    private async Task<Tree> SeedAsync()
    {
        var created = await _db.Families(_access).CreateAsync(
            new CreateFamilyRequest("خلف", "سوهاج", ["عبد الباسط", "محمود", "سيد", "أحمد"], "owner@example.com"), Ct);
        _access.Grant = created.Grant;
        await using var db = _db.NewContext();
        var root = await db.Persons.SingleAsync(p => p.FatherId == null);
        var taqi = await _db.Persons(_access).AddSonAsync(new AddSonRequest(root.Id, "تقي", null, null, null), Ct);
        var mahmoud = await db.Persons.SingleAsync(p => p.Name == "محمود");
        var sayed = await db.Persons.SingleAsync(p => p.Name == "سيد");
        return new Tree(created.Family.Id, created.Grant, mahmoud.Id, sayed.Id, created.PersonId, taqi.Id);
    }

    /// <summary>Owner makes محمود a branch manager; returns the access his code gives.</summary>
    private async Task<(ManagerCodeResult Added, AccessGrant Grant)> AddMahmoudAsync(Tree t)
    {
        _access.Grant = t.Owner;
        var added = await _db.Managers(_access).AddAsync(t.FamilyId, new AddManagerRequest(t.Mahmoud, "mahmoud@example.com"), Ct);
        _access.Grant = null;
        var grant = await _db.Access(_access).UnlockAsync(t.FamilyId, new UnlockRequest(added.Code), Ct);
        return (added, grant);
    }

    [Fact]
    public async Task A_manager_code_opens_his_branch_with_his_name()
    {
        var t = await SeedAsync();
        var (added, grant) = await AddMahmoudAsync(t);

        Assert.Equal("محمود عبد الباسط", added.Manager.FullName);
        Assert.Equal(AccessRole.Manager, grant.Role);
        Assert.Equal(t.Mahmoud, grant.PersonId);
        Assert.Equal(added.Manager.Id, grant.ManagerId);
        Assert.Equal("محمود عبد الباسط", grant.Name);
    }

    [Fact]
    public async Task A_manager_edits_his_branch_only()
    {
        var t = await SeedAsync();
        var (_, grant) = await AddMahmoudAsync(t);
        _access.Grant = grant;
        var persons = _db.Persons(_access);

        await persons.AddSonAsync(new AddSonRequest(t.Ahmed, "يوسف", null, null, null), Ct);
        await persons.UpdateAsync(t.Sayed, new UpdatePersonRequest("سيد", 1, new DateOnly(1960, 1, 1), null), Ct);
        await persons.UpdateAsync(t.Mahmoud, new UpdatePersonRequest("محمود", 1, null, null, "01000000000"), Ct);

        var outside = await Assert.ThrowsAsync<AccessDeniedException>(() =>
            persons.UpdateAsync(t.Taqi, new UpdatePersonRequest("تقى", 2, null, null), Ct));
        Assert.Equal("OutsideBranch", outside.Code);
        await Assert.ThrowsAsync<AccessDeniedException>(() =>
            persons.AddSonAsync(new AddSonRequest(t.Taqi, "علي", null, null, null), Ct));
        await Assert.ThrowsAsync<AccessDeniedException>(() => persons.DeleteAsync(t.Taqi, Ct));
    }

    [Fact]
    public async Task By_default_a_manager_has_only_the_people_under_him()
    {
        var t = await SeedAsync();
        _access.Grant = t.Owner;
        var added = await _db.Managers(_access).AddAsync(t.FamilyId, new AddManagerRequest(t.Sayed, "s@example.com"), Ct);
        Assert.Equal([t.Sayed], added.Manager.Branches.Select(b => b.HeadId));

        _access.Grant = await _db.Access(_access).UnlockAsync(t.FamilyId, new UnlockRequest(added.Code), Ct);
        await _db.Persons(_access).AddSonAsync(new AddSonRequest(t.Ahmed, "يوسف", null, null, null), Ct);
        await Assert.ThrowsAsync<AccessDeniedException>(() =>
            _db.Persons(_access).UpdateAsync(t.Mahmoud, new UpdatePersonRequest("محمود", 1, null, null), Ct)); // his father
    }

    [Fact]
    public async Task The_owner_can_give_a_manager_the_branches_above_him_too()
    {
        var t = await SeedAsync();
        _access.Grant = t.Owner;
        var added = await _db.Managers(_access).AddAsync(t.FamilyId, new AddManagerRequest(t.Sayed, "s@example.com"), Ct);
        // his own branch, his father's (محمود) and his grandfather's (عبد الباسط = the whole tree)
        await using (var db = _db.NodesContext())
        {
            var root = await db.Persons.SingleAsync(p => p.FatherId == null);
            var updated = await _db.Managers(_access).SetBranchesAsync(t.FamilyId, added.Manager.Id,
                new SetBranchesRequest([t.Sayed, t.Mahmoud, root.Id]), Ct);
            Assert.Equal(3, updated.Branches.Count);
            Assert.Contains(updated.Branches, b => b.FullName == "عبد الباسط");
        }

        _access.Grant = await _db.Access(_access).UnlockAsync(t.FamilyId, new UnlockRequest(added.Code), Ct);
        Assert.Equal(t.Sayed, _access.Grant.PersonId);
        var persons = _db.Persons(_access);
        await persons.UpdateAsync(t.Mahmoud, new UpdatePersonRequest("محمود", 1, null, null, "01000000000"), Ct);
        await persons.AddSonAsync(new AddSonRequest(t.Taqi, "علي", null, null, null), Ct); // under the grandfather now
        await Assert.ThrowsAsync<DomainException>(() => persons.DeleteAsync(t.Sayed, Ct)); // himself

        // the owner narrows it back to his own branch
        _access.Grant = t.Owner;
        await _db.Managers(_access).SetBranchesAsync(t.FamilyId, added.Manager.Id, new SetBranchesRequest([]), Ct);
        _access.Grant = await _db.Access(_access).UnlockAsync(t.FamilyId, new UnlockRequest(added.Code), Ct);
        await Assert.ThrowsAsync<AccessDeniedException>(() =>
            _db.Persons(_access).UpdateAsync(t.Taqi, new UpdatePersonRequest("تقي", 2, null, null), Ct));
    }

    [Fact]
    public async Task A_manager_cannot_do_owner_things()
    {
        var t = await SeedAsync();
        var (added, grant) = await AddMahmoudAsync(t);
        _access.Grant = grant;

        await Assert.ThrowsAsync<AccessDeniedException>(() =>
            _db.Families(_access).AddRootFatherAsync(t.FamilyId, new AddRootFatherRequest("خلف"), Ct));
        await Assert.ThrowsAsync<AccessDeniedException>(() => _db.Managers(_access).ListAsync(t.FamilyId, Ct));
        await Assert.ThrowsAsync<AccessDeniedException>(() =>
            _db.Managers(_access).AddAsync(t.FamilyId, new AddManagerRequest(t.Taqi, "t@example.com"), Ct));
        await Assert.ThrowsAsync<AccessDeniedException>(() => _db.Managers(_access).RemoveAsync(t.FamilyId, added.Manager.Id, Ct));
        await Assert.ThrowsAsync<AccessDeniedException>(() => _db.Families(_access).GetOwnerSettingsAsync(t.FamilyId, Ct));
    }

    [Fact]
    public async Task A_manager_cannot_delete_the_head_of_his_own_branch()
    {
        var t = await SeedAsync();
        _access.Grant = t.Owner;
        var added = await _db.Managers(_access).AddAsync(t.FamilyId,
            new AddManagerRequest(t.Ahmed, "a@example.com", [t.Ahmed, t.Sayed]), Ct);
        var yousef = await _db.Persons(_access).AddSonAsync(new AddSonRequest(t.Ahmed, "يوسف", null, null, null), Ct);
        _access.Grant = await _db.Access(_access).UnlockAsync(t.FamilyId, new UnlockRequest(added.Code), Ct);

        await _db.Persons(_access).DeleteAsync(yousef.Id, Ct);
        await Assert.ThrowsAsync<DomainException>(() => _db.Persons(_access).DeleteAsync(t.Ahmed, Ct));
    }

    [Fact]
    public async Task Removing_a_manager_or_resetting_his_code_ends_his_access()
    {
        var t = await SeedAsync();
        var (added, grant) = await AddMahmoudAsync(t);

        _access.Grant = t.Owner;
        var reset = await _db.Managers(_access).ResetCodeAsync(t.FamilyId, added.Manager.Id, Ct);
        Assert.NotEqual(added.Code, reset.Code);

        _access.Grant = grant;
        var expired = await Assert.ThrowsAsync<AccessDeniedException>(() =>
            _db.Persons(_access).UpdateAsync(t.Sayed, new UpdatePersonRequest("سيد", 1, null, null), Ct));
        Assert.Equal("AccessExpired", expired.Code);
        await Assert.ThrowsAsync<AccessDeniedException>(() =>
            _db.Access(_access).UnlockAsync(t.FamilyId, new UnlockRequest(added.Code), Ct));

        var fresh = await _db.Access(_access).UnlockAsync(t.FamilyId, new UnlockRequest(reset.Code), Ct);
        _access.Grant = t.Owner;
        await _db.Managers(_access).RemoveAsync(t.FamilyId, added.Manager.Id, Ct);
        Assert.Empty(await _db.Managers(_access).ListAsync(t.FamilyId, Ct));

        _access.Grant = fresh;
        await Assert.ThrowsAsync<AccessDeniedException>(() =>
            _db.Persons(_access).UpdateAsync(t.Sayed, new UpdatePersonRequest("سيد", 1, null, null), Ct));
        await Assert.ThrowsAsync<AccessDeniedException>(() =>
            _db.Access(_access).UnlockAsync(t.FamilyId, new UnlockRequest(reset.Code), Ct));
    }

    [Fact]
    public async Task A_manager_can_change_his_own_code()
    {
        var t = await SeedAsync();
        var (_, grant) = await AddMahmoudAsync(t);
        _access.Grant = grant;

        var changed = await _db.Access(_access).ChangeCodeAsync(t.FamilyId, new ChangeCodeRequest("محمود123"), Ct);
        Assert.Equal(AccessRole.Manager, changed.Grant.Role);

        _access.Grant = null;
        var again = await _db.Access(_access).UnlockAsync(t.FamilyId, new UnlockRequest("محمود123"), Ct);
        Assert.Equal(AccessRole.Manager, again.Role);
    }

    [Fact]
    public async Task Two_people_in_one_tree_cannot_share_a_code()
    {
        var t = await SeedAsync();
        _access.Grant = t.Owner;
        await _db.Access(_access).ChangeCodeAsync(t.FamilyId, new ChangeCodeRequest("OWNER-1234"), Ct);
        _access.Grant = await _db.Access(_access).UnlockAsync(t.FamilyId, new UnlockRequest("OWNER-1234"), Ct);
        var (_, managerGrant) = await AddMahmoudAsync(t with { Owner = _access.Grant });

        _access.Grant = managerGrant;
        await Assert.ThrowsAsync<DomainException>(() =>
            _db.Access(_access).ChangeCodeAsync(t.FamilyId, new ChangeCodeRequest("owner 1234"), Ct));
    }

    [Fact]
    public async Task The_same_person_cannot_be_made_manager_twice()
    {
        var t = await SeedAsync();
        await AddMahmoudAsync(t);
        _access.Grant = t.Owner;
        await Assert.ThrowsAsync<DomainException>(() =>
            _db.Managers(_access).AddAsync(t.FamilyId, new AddManagerRequest(t.Mahmoud, "x@example.com"), Ct));
    }

    [Fact]
    public async Task A_manager_sees_only_the_deleted_people_of_his_branch()
    {
        var t = await SeedAsync();
        _access.Grant = t.Owner;
        var yousef = await _db.Persons(_access).AddSonAsync(new AddSonRequest(t.Ahmed, "يوسف", null, null, null), Ct);
        await _db.Persons(_access).DeleteAsync(yousef.Id, Ct);
        await _db.Persons(_access).DeleteAsync(t.Taqi, Ct);

        var (_, grant) = await AddMahmoudAsync(t);
        _access.Grant = grant;
        var deleted = await _db.Persons(_access).GetDeletedAsync(t.FamilyId, Ct);
        Assert.Equal([yousef.Id], deleted.Select(d => d.Id));
        await Assert.ThrowsAsync<AccessDeniedException>(() => _db.Persons(_access).RestoreAsync(t.Taqi, Ct));
    }
}
