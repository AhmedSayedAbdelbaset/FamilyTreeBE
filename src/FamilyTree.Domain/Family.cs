namespace FamilyTree.Domain;

public class Family
{
    public const int NameMaxLength = 60;
    public const int LocationMaxLength = 60;

    private Family() { }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public string Name { get; private set; } = string.Empty;
    public string NormalizedName { get; private set; } = string.Empty;

    /// <summary>City / governorate; distinguishes families that share a name.</summary>
    public string Location { get; private set; } = string.Empty;
    public string NormalizedLocation { get; private set; } = string.Empty;

    public DateTime CreatedAt { get; private set; } = DateTime.UtcNow;

    public List<Person> Members { get; private set; } = [];

    public static Family Create(string name, string location)
    {
        var family = new Family();
        family.Name = Guard.Text(name, NameMaxLength, "اسم العائلة");
        family.NormalizedName = NameNormalizer.Normalize(family.Name);
        family.Location = Guard.Text(location, LocationMaxLength, "مكان العائلة");
        family.NormalizedLocation = NameNormalizer.Normalize(family.Location);
        return family;
    }
}
