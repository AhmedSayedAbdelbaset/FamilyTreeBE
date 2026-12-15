using FamilyTree.Api.Access;
using FamilyTree.Api.Infrastructure;
using FamilyTree.Application.Access;
using FamilyTree.Application.Contracts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace FamilyTree.Api.Controllers;

/// <summary>Entering a family: as a member (four-part name) or with a secret code.</summary>
[ApiController]
[Route("api/families/{familyId:guid}/access")]
public class AccessController(AccessService access, AccessTokens tokens) : ControllerBase
{
    /// <summary>What the token sent with this request allows. 204 = visitor (or the code changed since).</summary>
    [HttpGet]
    public async Task<ActionResult<AccessResponse>> Current(Guid familyId, CancellationToken ct)
    {
        var grant = await access.CurrentAsync(familyId, ct);
        return grant is null ? NoContent() : AccessResponse.From(grant, tokens);
    }

    [HttpPost("code")]
    [EnableRateLimiting(RateLimits.SecretCode)]
    public async Task<AccessResponse> Unlock(Guid familyId, UnlockRequest request, CancellationToken ct) =>
        AccessResponse.From(await access.UnlockAsync(familyId, request, ct), tokens);

    [HttpPost("member")]
    public async Task<MemberAccessResponse> Member(Guid familyId, MemberAccessRequest request, CancellationToken ct)
    {
        var result = await access.MemberAsync(familyId, request, ct);
        return new MemberAccessResponse(result.Status, result.Persons, result.MissingNames,
            result.Grant is null ? null : AccessResponse.From(result.Grant, tokens));
    }

    /// <summary>Owner changes the code. The response carries the new code (shown once) and a fresh token.</summary>
    [HttpPut("code")]
    public async Task<ChangeCodeResponse> ChangeCode(Guid familyId, ChangeCodeRequest request, CancellationToken ct)
    {
        var result = await access.ChangeCodeAsync(familyId, request, ct);
        return new ChangeCodeResponse(result.Code, AccessResponse.From(result.Grant, tokens));
    }
}

public record MemberAccessResponse(
    IdentifyStatus Status,
    IReadOnlyList<PersonMatchDto> Persons,
    IReadOnlyList<string> MissingNames,
    AccessResponse? Access);

public record ChangeCodeResponse(string Code, AccessResponse Access);
