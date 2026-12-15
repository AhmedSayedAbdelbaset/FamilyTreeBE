namespace FamilyTree.Domain;

/// <summary>One line in a family's history: who did what, when (and his phone for requests).</summary>
public class AuditEntry
{
    public const int ActorMaxLength = 200;
    public const int SummaryMaxLength = 1000;

    private AuditEntry() { }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid FamilyId { get; private set; }
    public DateTime At { get; private set; } = DateTime.UtcNow;
    public string Actor { get; private set; } = string.Empty;
    public string? ActorPhone { get; private set; }

    /// <summary>Short machine name, e.g. "AddSon", "Delete", "RequestApproved".</summary>
    public string Action { get; private set; } = string.Empty;

    /// <summary>The person it is about, if any (used to show a manager his branches' history).</summary>
    public Guid? PersonId { get; private set; }

    /// <summary>Arabic sentence shown in the history page.</summary>
    public string Summary { get; private set; } = string.Empty;

    public static AuditEntry Of(Guid familyId, string actor, string action, string summary, Guid? personId = null, string? actorPhone = null) =>
        new()
        {
            FamilyId = familyId,
            Actor = PersonVersion.Truncate(actor, ActorMaxLength),
            Action = action,
            Summary = PersonVersion.Truncate(summary, SummaryMaxLength),
            PersonId = personId,
            ActorPhone = actorPhone,
        };
}
