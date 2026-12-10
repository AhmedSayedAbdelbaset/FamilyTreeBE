using System.Text.Json.Serialization;

namespace FamilyTree.Application.Contracts;

public record FamilyDto(Guid Id, string Name, string Location, Guid? RootPersonId, int MembersCount);

public record PersonDto(
    Guid Id,
    Guid? FatherId,
    string Name,
    int BirthOrder,
    DateOnly? BirthDate,
    DateOnly? DeathDate);

/// <summary>The whole family as a flat list; the client builds the tree from FatherId.</summary>
public record FamilyTreeDto(FamilyDto Family, IReadOnlyList<PersonDto> Persons);

/// <summary>A person shown to the user for confirmation, with his name chain ("أحمد سيد محمود عبد الباسط").</summary>
public record PersonMatchDto(Guid Id, string FullName);

public record CreateFamilyRequest(string Name, string Location, IReadOnlyList<string> Lineage);

public record CreateFamilyResult(FamilyDto Family, Guid PersonId);

public record AddSonRequest(Guid FatherId, string Name, int? BirthOrder, DateOnly? BirthDate, DateOnly? DeathDate);

public record UpdatePersonRequest(string Name, int BirthOrder, DateOnly? BirthDate, DateOnly? DeathDate);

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
