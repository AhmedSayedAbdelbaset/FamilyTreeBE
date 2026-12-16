using System.Text.Json.Serialization;

namespace FamilyTree.Domain;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ChangeRequestType
{
    /// <summary>Add a son (or a chain: son, grandson...) under <see cref="ChangeRequest.TargetPersonId"/>.</summary>
    AddSon,
    /// <summary>Change the target's name, order, dates or phone.</summary>
    Edit,
    /// <summary>Delete the target (soft).</summary>
    Delete,
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ChangeRequestStatus
{
    Pending,
    Approved,
    Rejected,
}

/// <summary>
/// A change asked for by someone without a code: a family member (a request) or a visitor (a suggestion).
/// The owner or the manager of the branch approves or rejects it; approving applies it.
/// </summary>
public class ChangeRequest
{
    public const int NamesMaxLength = 400;
    public const int RequesterNameMaxLength = 200;
    public const int NoteMaxLength = 500;

    private ChangeRequest() { }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid FamilyId { get; private set; }
    public ChangeRequestType Type { get; private set; }

    /// <summary>AddSon: the father. Edit / Delete: the person.</summary>
    public Guid TargetPersonId { get; private set; }

    // ---- what is asked for ----

    /// <summary>AddSon: names from the son down, joined with "|". Edit: the new name.</summary>
    public string? Names { get; private set; }
    public int? BirthOrder { get; private set; }
    public DateOnly? BirthDate { get; private set; }
    public DateOnly? DeathDate { get; private set; }
    /// <summary>Phone of the person added or edited (optional).</summary>
    public string? Phone { get; private set; }
    public string? Job { get; private set; }
    public string? Note { get; private set; }

    // ---- who asks ----

    public string RequesterName { get; private set; } = string.Empty;
    public string RequesterPhone { get; private set; } = string.Empty;
    /// <summary>Set when he entered as a member found in the tree.</summary>
    public Guid? RequesterPersonId { get; private set; }
    /// <summary>False = a suggestion from someone outside the family.</summary>
    public bool IsFamilyMember { get; private set; }

    // ---- decision ----

    public ChangeRequestStatus Status { get; private set; } = ChangeRequestStatus.Pending;
    public DateTime CreatedAt { get; private set; } = DateTime.UtcNow;
    public DateTime? DecidedAt { get; private set; }
    public string? DecidedBy { get; private set; }
    public string? DecisionNote { get; private set; }

    public IReadOnlyList<string> NameList =>
        string.IsNullOrEmpty(Names) ? [] : Names.Split('|', StringSplitOptions.RemoveEmptyEntries);

    public static ChangeRequest AddSon(Guid familyId, Guid fatherId, IReadOnlyList<string> names,
        DateOnly? birthDate, string? phone, Requester requester, string? note, string? job = null)
    {
        if (names.Count == 0) throw new DomainException("اسم الابن مطلوب.");
        var cleaned = names.Select(n => Guard.Text(n, Person.NameMaxLength, "الاسم")).ToList();
        var joined = string.Join('|', cleaned);
        if (joined.Length > NamesMaxLength) throw new DomainException("الأسماء كتير.");

        var request = New(familyId, ChangeRequestType.AddSon, fatherId, requester, note);
        request.Names = joined;
        request.BirthDate = birthDate;
        request.Phone = Guard.Phone(phone);
        request.Job = Guard.OptionalText(job, Person.JobMaxLength, "الوظيفة");
        return request;
    }

    public static ChangeRequest Edit(Guid familyId, Guid personId, string name, int birthOrder,
        DateOnly? birthDate, DateOnly? deathDate, string? phone, Requester requester, string? note, string? job = null)
    {
        if (birthOrder < 1) throw new DomainException("ترتيب الابن بين إخواته لازم يكون 1 أو أكثر.");
        if (birthDate is not null && deathDate is not null && deathDate < birthDate)
            throw new DomainException("تاريخ الوفاة لازم يكون بعد تاريخ الميلاد.");

        var request = New(familyId, ChangeRequestType.Edit, personId, requester, note);
        request.Names = Guard.Text(name, Person.NameMaxLength, "الاسم");
        request.BirthOrder = birthOrder;
        request.BirthDate = birthDate;
        request.DeathDate = deathDate;
        request.Phone = Guard.Phone(phone);
        request.Job = Guard.OptionalText(job, Person.JobMaxLength, "الوظيفة");
        return request;
    }

    public static ChangeRequest Delete(Guid familyId, Guid personId, Requester requester, string? note) =>
        New(familyId, ChangeRequestType.Delete, personId, requester, note);

    private static ChangeRequest New(Guid familyId, ChangeRequestType type, Guid target, Requester requester, string? note) => new()
    {
        FamilyId = familyId,
        Type = type,
        TargetPersonId = target,
        RequesterName = Guard.Text(requester.Name, RequesterNameMaxLength, "اسمك"),
        RequesterPhone = Guard.RequiredPhone(requester.Phone, "رقم تليفونك"),
        RequesterPersonId = requester.PersonId,
        IsFamilyMember = requester.IsFamilyMember,
        Note = CleanNote(note),
    };

    public void Approve(string decidedBy, string? note) => Decide(ChangeRequestStatus.Approved, decidedBy, note);

    public void Reject(string decidedBy, string? note) => Decide(ChangeRequestStatus.Rejected, decidedBy, note);

    private void Decide(ChangeRequestStatus status, string decidedBy, string? note)
    {
        if (Status != ChangeRequestStatus.Pending) throw new DomainException("الطلب ده اتردّ عليه قبل كده.");
        Status = status;
        DecidedAt = DateTime.UtcNow;
        DecidedBy = PersonVersion.Truncate(decidedBy, RequesterNameMaxLength);
        DecisionNote = CleanNote(note);
    }

    private static string? CleanNote(string? note)
    {
        var trimmed = note?.Trim();
        if (string.IsNullOrEmpty(trimmed)) return null;
        return trimmed.Length > NoteMaxLength ? trimmed[..NoteMaxLength] : trimmed;
    }
}

/// <summary>Who sends a request.</summary>
public record Requester(string Name, string Phone, Guid? PersonId, bool IsFamilyMember);
