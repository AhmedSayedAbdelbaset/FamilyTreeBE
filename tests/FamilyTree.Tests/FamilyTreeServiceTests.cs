using FamilyTree.Application.Abstractions;
using FamilyTree.Application.Access;
using FamilyTree.Application.Contracts;
using FamilyTree.Application.Services;
using FamilyTree.Domain;
using Microsoft.EntityFrameworkCore;

namespace FamilyTree.Tests;

public class FamilyTreeServiceTests : IDisposable
{
    private readonly TestDb _db = new();
    private static readonly CancellationToken Ct = CancellationToken.None;

    public void Dispose() => _db.Dispose();

    /// <summary>Who the services think is calling. Seeding makes the test the owner.</summary>
    private readonly FakeAccess _access = new();

    private FamilyService Families() => _db.Families(_access);
    private PersonService Persons() => _db.Persons(_access);
    private IdentificationService Identification() => new(_db.NewContext());

    /// <summary>
    /// عبد الباسط
    ///  ├ تقي، محمد، كامل
    ///  └ محمود
    ///     └ سيد
    ///        └ أحمد، محمد، محمود
    /// </summary>
    private async Task<(Guid FamilyId, Guid AhmedId)> SeedAbdelbasetAsync(string location = "سوهاج")
    {
        var created = await Families().CreateAsync(
            new CreateFamilyRequest("خلف", location, ["عبد الباسط", "محمود", "سيد", "أحمد"], "owner@example.com"), Ct);
        _access.Grant = created.Grant;

        await using var db = _db.NewContext();
        var root = await db.Persons.SingleAsync(p => p.FamilyId == created.Family.Id && p.FatherId == null);
        var sayed = await db.Persons.SingleAsync(p => p.FamilyId == created.Family.Id && p.Name == "سيد");

        foreach (var name in new[] { "تقي", "محمد", "كامل" })
            await Persons().AddSonAsync(new AddSonRequest(root.Id, name, null, null, null), Ct);
        foreach (var name in new[] { "محمد", "محمود" })
            await Persons().AddSonAsync(new AddSonRequest(sayed.Id, name, null, null, null), Ct);

        return (created.Family.Id, created.PersonId);
    }

    private static IdentifyRequest Ask(string first, string father, string grandfather, string greatGrandfather,
        string family = "خلف", string? location = null, Guid? familyId = null) =>
        new(first, father, grandfather, greatGrandfather, family, location, familyId);

    [Fact]
    public async Task Create_family_builds_the_paternal_chain()
    {
        var (familyId, ahmedId) = await SeedAbdelbasetAsync();

        var tree = await Families().GetTreeAsync(familyId, Ct);

        Assert.Equal(9, tree.Persons.Count);
        Assert.Equal(9, tree.Family.MembersCount);
        var byId = tree.Persons.ToDictionary(p => p.Id);
        var chain = new List<string>();
        for (Guid? id = ahmedId; id is { } current; id = byId[current].FatherId) chain.Add(byId[current].Name);
        Assert.Equal(["أحمد", "سيد", "محمود", "عبد الباسط"], chain);
        Assert.Equal(byId.Values.Single(p => p.FatherId == null).Id, tree.Family.RootPersonId);
    }

    [Fact]
    public async Task Sons_get_increasing_birth_order()
    {
        var (familyId, _) = await SeedAbdelbasetAsync();
        var tree = await Families().GetTreeAsync(familyId, Ct);
        var root = tree.Persons.Single(p => p.FatherId == null);

        var sons = tree.Persons.Where(p => p.FatherId == root.Id).OrderBy(p => p.BirthOrder).Select(p => p.Name);

        Assert.Equal(["محمود", "تقي", "محمد", "كامل"], sons);
    }

    [Fact]
    public async Task Same_family_name_and_location_cannot_be_created_twice()
    {
        await SeedAbdelbasetAsync();

        await Assert.ThrowsAsync<DomainException>(() => Families().CreateAsync(
            new CreateFamilyRequest("خلف", "سوهاج", ["علي"], "other@example.com"), Ct));
    }

    [Fact]
    public async Task Identify_finds_the_person_despite_spelling_differences()
    {
        var (_, ahmedId) = await SeedAbdelbasetAsync();

        var result = await Identification().IdentifyAsync(Ask("احمد", "سيد", "محمود", "عبدالباسط"), Ct);

        Assert.Equal(IdentifyStatus.Found, result.Status);
        var match = Assert.Single(result.Persons);
        Assert.Equal(ahmedId, match.Id);
        Assert.Equal("أحمد سيد محمود عبد الباسط", match.FullName);
    }

    [Fact]
    public async Task Identify_returns_partial_match_with_the_missing_names_top_down()
    {
        await SeedAbdelbasetAsync();

        // كامل is a son of عبد الباسط, but he has no recorded sons yet.
        var result = await Identification().IdentifyAsync(Ask("عمر", "يوسف", "كامل", "عبد الباسط"), Ct);

        Assert.Equal(IdentifyStatus.PartialMatch, result.Status);
        Assert.Equal("كامل عبد الباسط", Assert.Single(result.Persons).FullName);
        Assert.Equal(["يوسف", "عمر"], result.MissingNames);
    }

    [Fact]
    public async Task Partial_match_then_add_lineage_makes_the_person_found()
    {
        await SeedAbdelbasetAsync();
        var partial = await Identification().IdentifyAsync(Ask("عمر", "يوسف", "كامل", "عبد الباسط"), Ct);

        var added = await Persons().AddLineageAsync(partial.Persons[0].Id, new AddLineageRequest(partial.MissingNames), Ct);
        var result = await Identification().IdentifyAsync(Ask("عمر", "يوسف", "كامل", "عبد الباسط"), Ct);

        Assert.Equal(IdentifyStatus.Found, result.Status);
        Assert.Equal(added.PersonId, Assert.Single(result.Persons).Id);
    }

    [Fact]
    public async Task Identify_does_not_match_a_same_named_person_in_another_branch()
    {
        await SeedAbdelbasetAsync();

        // There is a محمد under عبد الباسط and under سيد, but no محمد whose father is تقي.
        var result = await Identification().IdentifyAsync(Ask("محمد", "تقي", "عبد الباسط", "خلف"), Ct);

        Assert.Equal(IdentifyStatus.PartialMatch, result.Status);
        Assert.Equal("تقي عبد الباسط", Assert.Single(result.Persons).FullName);
        Assert.Equal(["محمد"], result.MissingNames);
    }

    [Fact]
    public async Task Ancestors_above_the_root_are_not_required_to_exist()
    {
        await SeedAbdelbasetAsync();

        // "خلف" (great-grandfather) is older than the recorded root عبد الباسط.
        var result = await Identification().IdentifyAsync(Ask("محمود", "عبد الباسط", "خلف", "علي"), Ct);

        Assert.Equal(IdentifyStatus.Found, result.Status);
        Assert.Equal("محمود عبد الباسط", Assert.Single(result.Persons).FullName);
    }

    [Fact]
    public async Task Identify_reports_unknown_family()
    {
        await SeedAbdelbasetAsync();

        var result = await Identification().IdentifyAsync(Ask("أحمد", "سيد", "محمود", "عبد الباسط", family: "الشريف"), Ct);

        Assert.Equal(IdentifyStatus.FamilyNotFound, result.Status);
    }

    [Fact]
    public async Task Identify_asks_to_choose_when_two_families_share_a_name()
    {
        await SeedAbdelbasetAsync("سوهاج");
        var (cairoFamilyId, cairoAhmedId) = await SeedAbdelbasetAsync("القاهرة");

        var ambiguous = await Identification().IdentifyAsync(Ask("أحمد", "سيد", "محمود", "عبد الباسط"), Ct);
        var chosen = await Identification().IdentifyAsync(Ask("أحمد", "سيد", "محمود", "عبد الباسط", familyId: cairoFamilyId), Ct);
        var byLocation = await Identification().IdentifyAsync(Ask("أحمد", "سيد", "محمود", "عبد الباسط", location: "القاهره"), Ct);

        Assert.Equal(IdentifyStatus.ChooseFamily, ambiguous.Status);
        Assert.Equal(2, ambiguous.Families.Count);
        Assert.Equal(cairoAhmedId, Assert.Single(chosen.Persons).Id);
        Assert.Equal(cairoAhmedId, Assert.Single(byLocation.Persons).Id);
    }

    [Fact]
    public async Task Identify_reports_no_match_when_nothing_in_the_chain_exists()
    {
        await SeedAbdelbasetAsync();

        var result = await Identification().IdentifyAsync(Ask("زياد", "عمرو", "حسن", "إبراهيم"), Ct);

        Assert.Equal(IdentifyStatus.NoMatch, result.Status);
        Assert.NotNull(result.Family);
    }

    [Fact]
    public async Task Adding_a_root_father_makes_him_the_new_root()
    {
        var (familyId, _) = await SeedAbdelbasetAsync();

        var khalaf = await Families().AddRootFatherAsync(familyId, new AddRootFatherRequest("خلف"), Ct);
        var tree = await Families().GetTreeAsync(familyId, Ct);

        Assert.Equal(khalaf.Id, tree.Family.RootPersonId);
        Assert.Equal(khalaf.Id, tree.Persons.Single(p => p.Name == "عبد الباسط").FatherId);
    }

    [Fact]
    public async Task Cannot_delete_a_person_with_sons_or_the_root()
    {
        var (familyId, ahmedId) = await SeedAbdelbasetAsync();
        var tree = await Families().GetTreeAsync(familyId, Ct);
        var sayed = tree.Persons.Single(p => p.Name == "سيد");

        await Assert.ThrowsAsync<DomainException>(() => Persons().DeleteAsync(sayed.Id, Ct));
        await Assert.ThrowsAsync<DomainException>(() => Persons().DeleteAsync(tree.Family.RootPersonId!.Value, Ct));

        await Persons().DeleteAsync(ahmedId, Ct);
        Assert.Equal(8, (await Families().GetTreeAsync(familyId, Ct)).Persons.Count);
    }

    [Fact]
    public async Task Update_rejects_death_before_birth()
    {
        var (_, ahmedId) = await SeedAbdelbasetAsync();

        await Assert.ThrowsAsync<DomainException>(() => Persons().UpdateAsync(ahmedId,
            new UpdatePersonRequest("أحمد", 1, new DateOnly(1990, 1, 1), new DateOnly(1980, 1, 1)), Ct));
    }

    private async Task<(PersonDto Root, List<PersonDto> Sons)> RootSonsAsync(Guid familyId)
    {
        var tree = await Families().GetTreeAsync(familyId, Ct);
        var root = tree.Persons.Single(p => p.FatherId == null);
        return (root, tree.Persons.Where(p => p.FatherId == root.Id).OrderBy(p => p.BirthOrder).ToList());
    }

    private Task<PersonDto> MoveAsync(PersonDto son, int order) =>
        Persons().UpdateAsync(son.Id, new UpdatePersonRequest(son.Name, order, son.BirthDate, son.DeathDate), Ct);

    [Fact]
    public async Task Moving_a_son_up_shifts_his_brothers_down()
    {
        var (familyId, _) = await SeedAbdelbasetAsync();
        var (_, sons) = await RootSonsAsync(familyId); // محمود 1، تقي 2، محمد 3، كامل 4

        await MoveAsync(sons.Single(p => p.Name == "كامل"), 1);

        var (_, after) = await RootSonsAsync(familyId);
        Assert.Equal(["كامل", "محمود", "تقي", "محمد"], after.Select(p => p.Name));
        Assert.Equal([1, 2, 3, 4], after.Select(p => p.BirthOrder));
    }

    [Fact]
    public async Task Moving_a_son_down_shifts_his_brothers_up()
    {
        var (familyId, _) = await SeedAbdelbasetAsync();
        var (_, sons) = await RootSonsAsync(familyId);

        await MoveAsync(sons.Single(p => p.Name == "محمود"), 3);

        var (_, after) = await RootSonsAsync(familyId);
        Assert.Equal(["تقي", "محمد", "محمود", "كامل"], after.Select(p => p.Name));
        Assert.Equal([1, 2, 3, 4], after.Select(p => p.BirthOrder));
    }

    [Fact]
    public async Task Order_past_the_last_brother_puts_him_last()
    {
        var (familyId, _) = await SeedAbdelbasetAsync();
        var (_, sons) = await RootSonsAsync(familyId);

        var moved = await MoveAsync(sons.Single(p => p.Name == "تقي"), 99);

        var (_, after) = await RootSonsAsync(familyId);
        Assert.Equal(4, moved.BirthOrder);
        Assert.Equal(["محمود", "محمد", "كامل", "تقي"], after.Select(p => p.Name));
    }

    [Fact]
    public async Task Renaming_without_changing_order_keeps_the_brothers_as_they_are()
    {
        var (familyId, _) = await SeedAbdelbasetAsync();
        var (_, sons) = await RootSonsAsync(familyId);
        var taqi = sons.Single(p => p.Name == "تقي");

        await Persons().UpdateAsync(taqi.Id, new UpdatePersonRequest("تقى", taqi.BirthOrder, null, null), Ct);

        var (_, after) = await RootSonsAsync(familyId);
        Assert.Equal(["محمود", "تقى", "محمد", "كامل"], after.Select(p => p.Name));
        Assert.Equal([1, 2, 3, 4], after.Select(p => p.BirthOrder));
    }

    [Fact]
    public async Task Deleting_a_son_closes_the_gap()
    {
        var (familyId, _) = await SeedAbdelbasetAsync();
        var (_, sons) = await RootSonsAsync(familyId);

        await Persons().DeleteAsync(sons.Single(p => p.Name == "تقي").Id, Ct);

        var (_, after) = await RootSonsAsync(familyId);
        Assert.Equal(["محمود", "محمد", "كامل"], after.Select(p => p.Name));
        Assert.Equal([1, 2, 3], after.Select(p => p.BirthOrder));
    }

    [Fact]
    public async Task Unknown_person_throws_not_found()
    {
        await Assert.ThrowsAsync<NotFoundException>(() =>
            Persons().AddSonAsync(new AddSonRequest(Guid.NewGuid(), "علي", null, null, null), Ct));
    }
}
