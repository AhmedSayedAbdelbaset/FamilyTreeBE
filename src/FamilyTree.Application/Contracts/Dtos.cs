using System.Text.Json.Serialization;
using FamilyTree.Application.Access;

namespace FamilyTree.Application.Contracts;

public record FamilyDto(Guid Id, string Name, string Location, Guid? RootPersonId, int MembersCount);

public record PersonDto(
    Guid Id,
    Guid? FatherId,
    string Name,
    int BirthOrder,
    DateOnly? BirthDate,
    DateOnly? DeathDate,
    string? Phone);

/// <summary>The whole family as a flat list; the client builds the tree from FatherId.</summary>
public record FamilyTreeDto(FamilyDto Family, IReadOnlyList<PersonDto> Persons);

/// <summary>A person shown to the user for confirmation, with his name chain ("أحمد سيد محمود عبد الباسط").</summary>
public record PersonMatchDto(Guid Id, string FullName);

public record CreateFamilyRequest(string Name, string Location, IReadOnlyList<string> Lineage, string OwnerEmail);

/// <summary><paramref name="Code"/> is shown to the creator once; only its hash is stored.</summary>
public record CreateFamilyResult(FamilyDto Family, Guid PersonId, string Code, AccessGrant Grant);

public record AddSonRequest(Guid FatherId, string Name, int? BirthOrder, DateOnly? BirthDate, DateOnly? DeathDate,
    string? Phone = null);

public record UpdatePersonRequest(string Name, int BirthOrder, DateOnly? BirthDate, DateOnly? DeathDate,
    string? Phone = null);

public record UnlockRequest(string Code);

public record MemberAccessRequest(
    string FirstName,
    string FatherName,
    string GrandfatherName,
    string GreatGrandfatherName,
    Guid? PersonId = null);

/// <summary>
/// Found + Grant: he is in the tree. Found without Grant: several people share the name, pick one from Persons.
/// PartialMatch / NoMatch: not in the tree yet.
/// </summary>
public record MemberAccessResult(
    IdentifyStatus Status,
    IReadOnlyList<PersonMatchDto> Persons,
    IReadOnlyList<string> MissingNames,
    AccessGrant? Grant);

/// <summary>Empty <paramref name="NewCode"/> = generate a random one.</summary>
public record ChangeCodeRequest(string? NewCode);

public record ChangeCodeResult(string Code, AccessGrant Grant);

public record ChangeEmailRequest(string Email);

public record OwnerSettingsDto(string? OwnerEmail);

public record DeletedPersonDto(Guid Id, Guid? FatherId, string FullName, DateTime? DeletedAt, string? DeletedBy, bool CanRestore);

/// <summary>A branch: its head and his full name.</summary>
public record BranchDto(Guid HeadId, string FullName);

public record BranchManagerDto(Guid Id, Guid PersonId, string FullName, string Email, DateTime CreatedAt,
    IReadOnlyList<BranchDto> Branches);

/// <param name="BranchHeadIds">Heads of the branches he manages (his own, his father's...). Empty = his own branch.</param>
public record AddManagerRequest(Guid PersonId, string Email, IReadOnlyList<Guid>? BranchHeadIds = null);

public record SetBranchesRequest(IReadOnlyList<Guid> BranchHeadIds);

/// <summary><paramref name="Code"/> is shown to the owner once, to pass on to the manager.</summary>
public record ManagerCodeResult(BranchManagerDto Manager, string Code);

public record PersonVersionDto(
    Guid Id,
    string Name,
    int BirthOrder,
    DateOnly? BirthDate,
    DateOnly? DeathDate,
    string? Phone,
    DateTime ChangedAt,
    string ChangedBy);

public record AddRootFatherRequest(string Name);

/// <summary>Names ordered from the person's direct son down to the newest descendant.</summary>
public record AddLineageRequest(IReadOnlyList<string> Names);

public record AddLineageResult(Guid PersonId);

public record IdentifyRequest(
    string FirstName,
    string FatherName,
    string GrandfatherName,
    string GreatGrandfatherName,
    string FamilyName,
    string? Location,
    Guid? FamilyId);

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum IdentifyStatus
{
    /// <summary>No family with this name (and location). Offer to create it.</summary>
    FamilyNotFound,
    /// <summary>Several families share the name. Client picks one and retries with FamilyId.</summary>
    ChooseFamily,
    /// <summary>The person exists. Persons holds one or more candidates.</summary>
    Found,
    /// <summary>Only an ancestor exists. Persons holds the candidates; MissingNames must be added under him.</summary>
    PartialMatch,
    /// <summary>The family exists but nothing in the name chain matches.</summary>
    NoMatch,
}

public record IdentifyResult(
    IdentifyStatus Status,
    FamilyDto? Family,
    IReadOnlyList<FamilyDto> Families,
    IReadOnlyList<PersonMatchDto> Persons,
    IReadOnlyList<string> MissingNames)
{
    public static IdentifyResult Of(IdentifyStatus status, FamilyDto? family = null,
        IReadOnlyList<FamilyDto>? families = null, IReadOnlyList<PersonMatchDto>? persons = null,
        IReadOnlyList<string>? missingNames = null) =>
        new(status, family, families ?? [], persons ?? [], missingNames ?? []);
}
