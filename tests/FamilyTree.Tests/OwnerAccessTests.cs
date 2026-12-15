using FamilyTree.Application.Abstractions;
using FamilyTree.Application.Access;
using FamilyTree.Application.Contracts;
using FamilyTree.Domain;
using Microsoft.EntityFrameworkCore;

namespace FamilyTree.Tests;

/// <summary>Phase 2, task 1: owner code, member access, phones, soft delete and soft edit.</summary>
public class OwnerAccessTests : IDisposable
{
    private readonly TestDb _db = new();
    private readonly FakeAccess _access = new();
    private static readonly CancellationToken Ct = CancellationToken.None;

    public void Dispose() => _db.Dispose();

    /// <summary>عبد الباسط ← محمود ← سيد ← أحمد، وسيد له كمان محمد ومحمود. The test is the owner afterwards.</summary>
    private async Task<(CreateFamilyResult Created, Guid SayedId)> SeedAsync()
    {
        var created = await _db.Families(_access).CreateAsync(
            new CreateFamilyRequest("خلف", "سوهاج", ["عبد الباسط", "محمود", "سيد", "أحمد"], "Owner@Example.com"), Ct);
        _access.Grant = created.Grant;

        await using var db = _db.NewContext();
        var sayed = await db.Persons.SingleAsync(p => p.FamilyId == created.Family.Id && p.Name == "سيد");
        foreach (var name in new[] { "محمد", "محمود" })
            await _db.Persons(_access).AddSonAsync(new AddSonRequest(sayed.Id, name, null, null, null), Ct);
        return (created, sayed.Id);
    }

    private async Task<List<PersonDto>> SonsAsync(Guid familyId, Guid fatherId) =>
        (await _db.Families(_access).GetTreeAsync(familyId, Ct)).Persons
        .Where(p => p.FatherId == fatherId).OrderBy(p => p.BirthOrder).ToList();

    [Fact]
    public async Task Creating_a_tree_needs_a_valid_email()
    {
        await Assert.ThrowsAsync<DomainException>(() => _db.Families(_access).CreateAsync(
            new CreateFamilyRequest("خلف", "سوهاج", ["علي"], ""), Ct));
        await Assert.ThrowsAsync<DomainException>(() => _db.Families(_access).CreateAsync(
            new CreateFamilyRequest("خلف", "سوهاج", ["علي"], "not-an-email"), Ct));
    }

    [Fact]
    public async Task The_creator_gets_a_code_that_unlocks_the_tree_and_only_its_hash_is_stored()
    {
        var (created, _) = await SeedAsync();
        Assert.Matches("^[A-Z2-9]{4}-[A-Z2-9]{4}$", created.Code);
        Assert.Equal(AccessRole.Owner, created.Grant.Role);

        await using (var db = _db.NewContext())
        {
            var family = await db.Families.SingleAsync();
            Assert.Equal("owner@example.com", family.OwnerEmail);
            Assert.DoesNotContain(SecretCodes.Normalize(created.Code), family.OwnerCodeHash);
        }

        _access.Grant = null;
        // spaces, dashes and lower case don't matter
        var grant = await _db.Access(_access).UnlockAsync(created.Family.Id,
            new UnlockRequest(" " + created.Code.Replace("-", " ").ToLowerInvariant()), Ct);
        Assert.Equal(AccessRole.Owner, grant.Role);
    }

    [Fact]
    public async Task A_wrong_code_is_refused()
    {
        var (created, _) = await SeedAsync();
        var error = await Assert.ThrowsAsync<AccessDeniedException>(() =>
            _db.Access(_access).UnlockAsync(created.Family.Id, new UnlockRequest("WRONG-CODE"), Ct));
        Assert.Equal("WrongCode", error.Code);
    }

    [Fact]
    public async Task Visitors_and_members_cannot_change_the_tree()
    {
        var (created, sayedId) = await SeedAsync();
        var ahmedId = created.PersonId;

        foreach (var grant in new AccessGrant?[] { null, new(created.Family.Id, AccessRole.Member, 0, ahmedId, null, "أحمد") })
        {
            _access.Grant = grant;
            var persons = _db.Persons(_access);
            await AssertDenied(() => persons.AddSonAsync(new AddSonRequest(sayedId, "علي", null, null, null), Ct));
            await AssertDenied(() => persons.UpdateAsync(ahmedId, new UpdatePersonRequest("أحمد", 1, null, null), Ct));
            await AssertDenied(() => persons.DeleteAsync(ahmedId, Ct));
            await AssertDenied(() => _db.Families(_access).AddRootFatherAsync(created.Family.Id, new AddRootFatherRequest("خلف"), Ct));
        }

        static async Task AssertDenied(Func<Task> action) =>
            Assert.Equal("CodeRequired", (await Assert.ThrowsAsync<AccessDeniedException>(action)).Code);
    }

    [Fact]
    public async Task The_owner_code_of_one_tree_does_not_work_on_another()
    {
        var (first, _) = await SeedAsync();
        var other = await _db.Families(_access).CreateAsync(
            new CreateFamilyRequest("الشاني", "الهرم", ["حسن"], "x@example.com"), Ct);

        _access.Grant = first.Grant;
        await Assert.ThrowsAsync<AccessDeniedException>(() => _db.Persons(_access).UpdateAsync(other.PersonId,
            new UpdatePersonRequest("حسين", 1, null, null), Ct));
    }

    [Fact]
    public async Task Changing_the_code_ends_access_given_with_the_old_one()
    {
        var (created, _) = await SeedAsync();
        var oldGrant = created.Grant;

        var changed = await _db.Access(_access).ChangeCodeAsync(created.Family.Id, new ChangeCodeRequest("سر-العيلة-2026"), Ct);
        Assert.Equal("سرالعيلة2026", changed.Code);

        _access.Grant = oldGrant;
        var error = await Assert.ThrowsAsync<AccessDeniedException>(() =>
            _db.Persons(_access).UpdateAsync(created.PersonId, new UpdatePersonRequest("أحمد", 1, null, null), Ct));
        Assert.Equal("AccessExpired", error.Code);
        Assert.Null(await _db.Access(_access).CurrentAsync(created.Family.Id, Ct));

        _access.Grant = null;
        var fresh = await _db.Access(_access).UnlockAsync(created.Family.Id, new UnlockRequest("سر العيلة 2026"), Ct);
        _access.Grant = fresh;
        await _db.Persons(_access).UpdateAsync(created.PersonId, new UpdatePersonRequest("أحمد", 1, null, null), Ct);
    }

    [Fact]
    public async Task A_chosen_code_must_be_long_enough()
    {
        var (created, _) = await SeedAsync();
        await Assert.ThrowsAsync<DomainException>(() =>
            _db.Access(_access).ChangeCodeAsync(created.Family.Id, new ChangeCodeRequest("12 3"), Ct));
    }

    [Fact]
    public async Task A_family_member_found_by_name_gets_member_access()
    {
        var (created, _) = await SeedAsync();
        _access.Grant = null;

        var found = await _db.Access(_access).MemberAsync(created.Family.Id,
            new MemberAccessRequest("احمد", "سيد", "محمود", "عبدالباسط"), Ct);
        Assert.Equal(IdentifyStatus.Found, found.Status);
        Assert.Equal(AccessRole.Member, found.Grant!.Role);
        Assert.Equal(created.PersonId, found.Grant.PersonId);
        Assert.Equal("أحمد سيد محمود عبد الباسط", found.Grant.Name);

        var stranger = await _db.Access(_access).MemberAsync(created.Family.Id,
            new MemberAccessRequest("علي", "سيد", "محمود", "عبد الباسط"), Ct);
        Assert.Equal(IdentifyStatus.PartialMatch, stranger.Status);
        Assert.Null(stranger.Grant);
    }

    [Fact]
    public async Task Phones_are_shown_to_people_who_entered_the_family_only()
    {
        var (created, _) = await SeedAsync();
        await _db.Persons(_access).UpdateAsync(created.PersonId,
            new UpdatePersonRequest("أحمد", 1, null, null, "٠١٠ ١٢٣٤ ٥٦٧٨"), Ct);

        string? PhoneIn(FamilyTreeDto tree) => tree.Persons.Single(p => p.Id == created.PersonId).Phone;

        Assert.Equal("01012345678", PhoneIn(await _db.Families(_access).GetTreeAsync(created.Family.Id, Ct)));

        _access.Grant = new AccessGrant(created.Family.Id, AccessRole.Member, 0, created.PersonId, null, "أحمد");
        Assert.Equal("01012345678", PhoneIn(await _db.Families(_access).GetTreeAsync(created.Family.Id, Ct)));

        _access.Grant = null;
        Assert.Null(PhoneIn(await _db.Families(_access).GetTreeAsync(created.Family.Id, Ct)));
    }

    [Fact]
    public async Task Phone_numbers_must_be_digits()
    {
        var (created, _) = await SeedAsync();
        await Assert.ThrowsAsync<DomainException>(() => _db.Persons(_access).UpdateAsync(created.PersonId,
            new UpdatePersonRequest("أحمد", 1, null, null, "مش رقم"), Ct));
        await Assert.ThrowsAsync<DomainException>(() => _db.Persons(_access).UpdateAsync(created.PersonId,
            new UpdatePersonRequest("أحمد", 1, null, null, "123"), Ct));
    }

    [Fact]
    public async Task Deleting_hides_the_person_and_restoring_puts_him_back_in_his_place()
    {
        var (created, sayedId) = await SeedAsync();
        var mohamed = (await SonsAsync(created.Family.Id, sayedId)).Single(p => p.Name == "محمد"); // أحمد 1، محمد 2، محمود 3

        await _db.Persons(_access).DeleteAsync(mohamed.Id, Ct);

        Assert.Equal(["أحمد", "محمود"], (await SonsAsync(created.Family.Id, sayedId)).Select(p => p.Name));
        var deleted = Assert.Single(await _db.Persons(_access).GetDeletedAsync(created.Family.Id, Ct));
        Assert.Equal("محمد سيد محمود عبد الباسط", deleted.FullName);
        Assert.Equal("صاحب الشجرة", deleted.DeletedBy);
        Assert.True(deleted.CanRestore);
        await using (var db = _db.NewContext())
            Assert.True(await db.Persons.IgnoreQueryFilters().AnyAsync(p => p.Id == mohamed.Id)); // still in the database

        await _db.Persons(_access).RestoreAsync(mohamed.Id, Ct);

        var sons = await SonsAsync(created.Family.Id, sayedId);
        Assert.Equal(["أحمد", "محمد", "محمود"], sons.Select(p => p.Name));
        Assert.Equal([1, 2, 3], sons.Select(p => p.BirthOrder));
        Assert.Empty(await _db.Persons(_access).GetDeletedAsync(created.Family.Id, Ct));
    }

    [Fact]
    public async Task A_son_cannot_come_back_while_his_father_is_deleted()
    {
        var (created, sayedId) = await SeedAsync();
        var ali = await _db.Persons(_access).AddSonAsync(new AddSonRequest(created.PersonId, "علي", null, null, null), Ct);
        await _db.Persons(_access).DeleteAsync(ali.Id, Ct);
        await _db.Persons(_access).DeleteAsync(created.PersonId, Ct); // أحمد has no living sons now

        var aliRow = (await _db.Persons(_access).GetDeletedAsync(created.Family.Id, Ct)).Single(p => p.Id == ali.Id);
        Assert.False(aliRow.CanRestore);
        await Assert.ThrowsAsync<DomainException>(() => _db.Persons(_access).RestoreAsync(ali.Id, Ct));

        await _db.Persons(_access).RestoreAsync(created.PersonId, Ct);
        await _db.Persons(_access).RestoreAsync(ali.Id, Ct);
        Assert.Single(await SonsAsync(created.Family.Id, created.PersonId));
    }

    [Fact]
    public async Task Every_edit_keeps_the_old_values_and_can_be_undone()
    {
        var (created, _) = await SeedAsync();
        var persons = _db.Persons(_access);
        await persons.UpdateAsync(created.PersonId, new UpdatePersonRequest("أحمد", 1, new DateOnly(1990, 5, 1), null, "01011111111"), Ct);
        await persons.UpdateAsync(created.PersonId, new UpdatePersonRequest("احمد سيد", 1, new DateOnly(1991, 5, 1), null, null), Ct);
        await persons.UpdateAsync(created.PersonId, new UpdatePersonRequest("احمد سيد", 1, new DateOnly(1991, 5, 1), null, null), Ct); // no change

        var versions = await _db.Persons(_access).GetVersionsAsync(created.PersonId, Ct);
        Assert.Equal(2, versions.Count);
        var beforeSecondEdit = versions[0]; // newest first
        Assert.Equal("أحمد", beforeSecondEdit.Name);
        Assert.Equal("01011111111", beforeSecondEdit.Phone);
        Assert.Equal("صاحب الشجرة", beforeSecondEdit.ChangedBy);

        var reverted = await _db.Persons(_access).RevertAsync(created.PersonId, beforeSecondEdit.Id, Ct);

        Assert.Equal("أحمد", reverted.Name);
        Assert.Equal(new DateOnly(1990, 5, 1), reverted.BirthDate);
        Assert.Equal("01011111111", reverted.Phone);
        Assert.Equal(3, (await _db.Persons(_access).GetVersionsAsync(created.PersonId, Ct)).Count); // the undo is undoable too
    }
}
