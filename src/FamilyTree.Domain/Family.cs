namespace FamilyTree.Domain;

public class Family
{
    public const int NameMaxLength = 60;
    public const int LocationMaxLength = 60;
    public const int CodeHashMaxLength = 200;

    private Family() { }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public string Name { get; private set; } = string.Empty;
    public string NormalizedName { get; private set; } = string.Empty;

    /// <summary>City / governorate; distinguishes families that share a name.</summary>
    public string Location { get; private set; } = string.Empty;
    public string NormalizedLocation { get; private set; } = string.Empty;

    /// <summary>Where requests and notifications go. Trees created before phase 2 may not have one yet.</summary>
    public string? OwnerEmail { get; private set; }

    /// <summary>Hash of the owner's secret code (never the code itself).</summary>
    public string? OwnerCodeHash { get; private set; }

    /// <summary>Bumped whenever the owner code changes, so access given with the old code stops working.</summary>
    public int OwnerCodeStamp { get; private set; }

    /// <summary>
    /// The owner's own place in the tree, so someone who picks him is asked for the code.
    /// Set when the tree is created; for older trees, the first time the owner enters the code after picking himself.
    /// </summary>
    public Guid? OwnerPersonId { get; private set; }

    public DateTime CreatedAt { get; private set; } = DateTime.UtcNow;

    public List<Person> Members { get; private set; } = [];

    public static Family Create(string name, string location, string ownerEmail, string ownerCodeHash)
    {
        var family = new Family();
        family.Name = Guard.Text(name, NameMaxLength, "اسم العائلة");
        family.NormalizedName = NameNormalizer.Normalize(family.Name);
        family.Location = Guard.Text(location, LocationMaxLength, "مكان العائلة");
        family.NormalizedLocation = NameNormalizer.Normalize(family.Location);
        family.SetOwnerEmail(ownerEmail);
        family.SetOwnerCode(ownerCodeHash);
        return family;
    }

    public void SetOwnerPerson(Guid personId) => OwnerPersonId = personId;

    public void SetOwnerEmail(string email) => OwnerEmail = Guard.Email(email);

    public void SetOwnerCode(string codeHash)
    {
        if (string.IsNullOrWhiteSpace(codeHash)) throw new DomainException("الكود السري مطلوب.");
        OwnerCodeHash = codeHash;
        OwnerCodeStamp++;
    }
}
