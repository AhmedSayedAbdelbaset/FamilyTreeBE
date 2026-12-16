namespace FamilyTree.Domain;

/// <summary>
/// What a person looked like before one edit ("soft edit"), so the edit can be undone.
/// </summary>
public class PersonVersion
{
    public const int ChangedByMaxLength = 200;

    private PersonVersion() { }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid PersonId { get; private set; }

    public string Name { get; private set; } = string.Empty;
    public int BirthOrder { get; private set; }
    public DateOnly? BirthDate { get; private set; }
    public DateOnly? DeathDate { get; private set; }
    public string? Phone { get; private set; }
    public string? Job { get; private set; }

    /// <summary>When the edit that replaced these values happened, and who made it.</summary>
    public DateTime ChangedAt { get; private set; } = DateTime.UtcNow;
    public string ChangedBy { get; private set; } = string.Empty;

    public static PersonVersion Of(Person person, string changedBy) => new()
    {
        PersonId = person.Id,
        Name = person.Name,
        BirthOrder = person.BirthOrder,
        BirthDate = person.BirthDate,
        DeathDate = person.DeathDate,
        Phone = person.Phone,
        Job = person.Job,
        ChangedBy = Truncate(changedBy, ChangedByMaxLength),
    };

    internal static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];
}
