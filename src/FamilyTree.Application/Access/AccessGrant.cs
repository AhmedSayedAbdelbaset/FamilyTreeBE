using System.Text.Json.Serialization;

namespace FamilyTree.Application.Access;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum AccessRole
{
    /// <summary>Said he is from the family and his four-part name was found in the tree. Can see phones.</summary>
    Member,
    /// <summary>Entered a branch manager's code. Edits his branch directly.</summary>
    Manager,
    /// <summary>Entered the tree owner's code. Edits everything.</summary>
    Owner,
}

/// <summary>
/// What a browser is allowed to do in one family. Handed out as a signed token after the
/// code (or the member's name) is checked; <see cref="Stamp"/> ties it to the code it was given with.
/// </summary>
/// <param name="PersonId">Member: the person he is. Manager: the head of his branch.</param>
/// <param name="ManagerId">Manager only.</param>
/// <param name="Name">Shown in the page header and written in the history.</param>
public record AccessGrant(
    Guid FamilyId,
    AccessRole Role,
    int Stamp,
    Guid? PersonId,
    Guid? ManagerId,
    string Name);

/// <summary>The grant sent with the current request, if any.</summary>
public interface ICurrentAccess
{
    AccessGrant? Grant { get; }
}
