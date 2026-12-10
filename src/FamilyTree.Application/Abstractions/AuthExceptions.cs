namespace FamilyTree.Application.Abstractions;

/// <summary>401: not signed in, or bad credentials / token. <see cref="Code"/> lets the client react.</summary>
public class UnauthorizedException(string message, string? code = null) : Exception(message)
{
    public string? Code { get; } = code;
}

/// <summary>403: signed in (or identified) but not allowed, e.g. email not confirmed yet.</summary>
public class ForbiddenException(string message, string? code = null) : Exception(message)
{
    public string? Code { get; } = code;
}
