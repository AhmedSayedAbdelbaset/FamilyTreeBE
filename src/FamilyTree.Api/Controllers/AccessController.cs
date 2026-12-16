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
        return grant is null ? NoContent() : await AccessResponse.FromAsync(grant, tokens, access, ct);
    }

    [HttpPost("code")]
    [EnableRateLimiting(RateLimits.SecretCode)]
    public async Task<AccessResponse> Unlock(Guid familyId, UnlockRequest request, CancellationToken ct) =>
        await AccessResponse.FromAsync(await access.UnlockAsync(familyId, request, ct), tokens, access, ct);

    [HttpPost("member")]
    public async Task<MemberAccessResponse> Member(Guid familyId, MemberAccessRequest request, CancellationToken ct)
    {
        var result = await access.MemberAsync(familyId, request, ct);
        return new MemberAccessResponse(result.Status, result.Persons, result.MissingNames,
            result.Grant is null ? null : await AccessResponse.FromAsync(result.Grant, tokens, access, ct));
    }

    /// <summary>He picked himself from the tree ("أنا فلان").</summary>
    [HttpPost("me/{personId:guid}")]
    public async Task<AccessResponse> PickMe(Guid familyId, Guid personId, CancellationToken ct) =>
        await AccessResponse.FromAsync(await access.PickedMemberAsync(familyId, personId, ct), tokens, access, ct);

    /// <summary>Owner changes the code. The response carries the new code (shown once) and a fresh token.</summary>
    [HttpPut("code")]
    public async Task<ChangeCodeResponse> ChangeCode(Guid familyId, ChangeCodeRequest request, CancellationToken ct)
    {
        var result = await access.ChangeCodeAsync(familyId, request, ct);
        return new ChangeCodeResponse(result.Code, await AccessResponse.FromAsync(result.Grant, tokens, access, ct));
    }
}

public record MemberAccessResponse(
    IdentifyStatus Status,
    IReadOnlyList<PersonMatchDto> Persons,
    IReadOnlyList<string> MissingNames,
    AccessResponse? Access);

public record ChangeCodeResponse(string Code, AccessResponse Access);
