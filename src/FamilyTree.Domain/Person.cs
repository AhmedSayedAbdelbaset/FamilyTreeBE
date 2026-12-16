namespace FamilyTree.Domain;

/// <summary>
/// A male member of a family (the tree tracks the paternal line only).
/// The family root is the only member without a father.
/// Deleting only marks him as deleted, so he can be restored.
/// </summary>
public class Person
{
    public const int NameMaxLength = 50;
    public const int JobMaxLength = 100;

    private Person() { }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid FamilyId { get; private set; }
    public Guid? FatherId { get; private set; }

    public string Name { get; private set; } = string.Empty;
    public string NormalizedName { get; private set; } = string.Empty;

    /// <summary>Position among siblings, 1 = eldest.</summary>
    public int BirthOrder { get; private set; }

    public DateOnly? BirthDate { get; private set; }
    public DateOnly? DeathDate { get; private set; }

    /// <summary>Optional; shown to family members only.</summary>
    public string? Phone { get; private set; }

    /// <summary>Optional job / profession.</summary>
    public string? Job { get; private set; }

    public bool IsDeleted { get; private set; }
    public DateTime? DeletedAt { get; private set; }
    public string? DeletedBy { get; private set; }

    public DateTime CreatedAt { get; private set; } = DateTime.UtcNow;

    public Family? Family { get; private set; }
    public Person? Father { get; private set; }
    public List<Person> Sons { get; private set; } = [];

    public static Person CreateRoot(Guid familyId, string name) =>
        Create(familyId, fatherId: null, name, birthOrder: 1, birthDate: null, deathDate: null, phone: null);

    public static Person CreateSon(Person father, string name, int birthOrder,
        DateOnly? birthDate = null, DateOnly? deathDate = null, string? phone = null, string? job = null) =>
        Create(father.FamilyId, father.Id, name, birthOrder, birthDate, deathDate, phone, job);

    private static Person Create(Guid familyId, Guid? fatherId, string name, int birthOrder,
        DateOnly? birthDate, DateOnly? deathDate, string? phone, string? job = null)
    {
        var person = new Person { FamilyId = familyId, FatherId = fatherId };
        person.Update(name, birthOrder, birthDate, deathDate, phone, job);
        return person;
    }

    public void Update(string name, int birthOrder, DateOnly? birthDate, DateOnly? deathDate, string? phone, string? job = null)
    {
        if (birthOrder < 1) throw new DomainException("ترتيب الابن بين إخواته لازم يكون 1 أو أكثر.");
        if (birthDate is not null && deathDate is not null && deathDate < birthDate)
            throw new DomainException("تاريخ الوفاة لازم يكون بعد تاريخ الميلاد.");

        Name = Guard.Text(name, NameMaxLength, "الاسم");
        NormalizedName = NameNormalizer.Normalize(Name);
        BirthOrder = birthOrder;
        BirthDate = birthDate;
        DeathDate = deathDate;
        Phone = Guard.Phone(phone);
        Job = Guard.OptionalText(job, JobMaxLength, "الوظيفة");
    }

    /// <summary>Used when brothers are renumbered after one of them moves, is removed or comes back.</summary>
    public void SetBirthOrder(int birthOrder)
    {
        if (birthOrder < 1) throw new DomainException("ترتيب الابن بين إخواته لازم يكون 1 أو أكثر.");
        BirthOrder = birthOrder;
    }

    public void MarkDeleted(string deletedBy)
    {
        IsDeleted = true;
        DeletedAt = DateTime.UtcNow;
        DeletedBy = deletedBy;
    }

    public void Restore()
    {
        IsDeleted = false;
        DeletedAt = null;
        DeletedBy = null;
    }

    /// <summary>Attaches a new ancestor above the current root.</summary>
    public void AttachToFather(Person father)
    {
        if (FatherId is not null) throw new DomainException("الشخص ده ليه أب بالفعل.");
        if (father.FamilyId != FamilyId) throw new DomainException("الأب لازم يكون من نفس العائلة.");
        FatherId = father.Id;
        Father = father;
    }
}
