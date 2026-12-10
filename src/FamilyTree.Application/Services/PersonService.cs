using FamilyTree.Application.Abstractions;
using FamilyTree.Application.Contracts;
using FamilyTree.Domain;
using Microsoft.EntityFrameworkCore;

namespace FamilyTree.Application.Services;

public class PersonService(IFamilyTreeDbContext db)
{
    public async Task<PersonDto> AddSonAsync(AddSonRequest request, CancellationToken ct)
    {
        var father = await db.Persons.FirstOrDefaultAsync(p => p.Id == request.FatherId, ct)
                     ?? throw NotFoundException.Person();

        var order = request.BirthOrder ?? await db.NextBirthOrderAsync(father.Id, ct);
        var son = Person.CreateSon(father, request.Name, order, request.BirthDate, request.DeathDate);
        db.Persons.Add(son);
        await db.SaveChangesAsync(ct);
        return son.ToDto();
    }

    /// <summary>Adds a chain of descendants: names[0] is a son of the person, names[1] his son, and so on.</summary>
    public async Task<AddLineageResult> AddLineageAsync(Guid personId, AddLineageRequest request, CancellationToken ct)
    {
        if (request.Names is not { Count: > 0 }) throw new DomainException("مفيش أسماء للإضافة.");

        var current = await db.Persons.FirstOrDefaultAsync(p => p.Id == personId, ct)
                      ?? throw NotFoundException.Person();

        var order = await db.NextBirthOrderAsync(current.Id, ct);
        foreach (var name in request.Names)
        {
            current = Person.CreateSon(current, name, order);
            db.Persons.Add(current);
            order = 1; // every following person is the first son of a brand-new person
        }

        await db.SaveChangesAsync(ct);
        return new AddLineageResult(current.Id);
    }

    public async Task<PersonDto> UpdateAsync(Guid id, UpdatePersonRequest request, CancellationToken ct)
    {
        var person = await db.Persons.FirstOrDefaultAsync(p => p.Id == id, ct) ?? throw NotFoundException.Person();
        var orderChanged = person.BirthOrder != request.BirthOrder;
        person.Update(request.Name, request.BirthOrder, request.BirthDate, request.DeathDate);

        // Moving a son to position N shifts his brothers so the order stays 1, 2, 3... with no ties.
        if (orderChanged && person.FatherId is { } fatherId)
        {
            var brothers = await OrderedSonsAsync(fatherId, except: person.Id, ct);
            brothers.Insert(Math.Min(request.BirthOrder, brothers.Count + 1) - 1, person);
            Renumber(brothers);
        }

        await db.SaveChangesAsync(ct);
        return person.ToDto();
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var person = await db.Persons.FirstOrDefaultAsync(p => p.Id == id, ct) ?? throw NotFoundException.Person();
        if (person.FatherId is null) throw new DomainException("مينفعش تمسح أول الشجرة.");
        if (await db.Persons.AnyAsync(p => p.FatherId == id, ct))
            throw new DomainException("مينفعش تمسح شخص ليه أولاد. امسح أولاده الأول.");

        db.Persons.Remove(person);
        Renumber(await OrderedSonsAsync(person.FatherId.Value, except: person.Id, ct)); // close the gap
        await db.SaveChangesAsync(ct);
    }

    private Task<List<Person>> OrderedSonsAsync(Guid fatherId, Guid except, CancellationToken ct) =>
        db.Persons.Where(p => p.FatherId == fatherId && p.Id != except)
            .OrderBy(p => p.BirthOrder).ThenBy(p => p.CreatedAt)
            .ToListAsync(ct);

    private static void Renumber(List<Person> sons)
    {
        for (var i = 0; i < sons.Count; i++) sons[i].SetBirthOrder(i + 1);
    }
}
