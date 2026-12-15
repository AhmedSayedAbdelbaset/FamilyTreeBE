using FamilyTree.Api.Infrastructure;
using FamilyTree.Application.Contracts;
using FamilyTree.Application.Requests;
using FamilyTree.Application.Services;
using FamilyTree.Domain;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace FamilyTree.Api.Controllers;

/// <summary>Requests / suggestions from people without a code, and the owner's or manager's decisions.</summary>
[ApiController]
public class RequestsController(RequestService requests, AuditTrail audit, IConfiguration config) : ControllerBase
{
    [HttpPost("api/families/{familyId:guid}/requests")]
    [EnableRateLimiting(RateLimits.Requests)]
    public Task<ChangeRequestDto> Create(Guid familyId, CreateChangeRequest request, CancellationToken ct) =>
        requests.CreateAsync(familyId, request, SiteUrl(), ct);

    [HttpGet("api/families/{familyId:guid}/requests")]
    public Task<IReadOnlyList<ChangeRequestDto>> List(Guid familyId, [FromQuery] ChangeRequestStatus? status, CancellationToken ct) =>
        requests.ListAsync(familyId, status, ct);

    [HttpPost("api/requests/{id:guid}/approve")]
    public Task<ChangeRequestDto> Approve(Guid id, DecideRequest decision, CancellationToken ct) =>
        requests.ApproveAsync(id, decision, ct);

    [HttpPost("api/requests/{id:guid}/reject")]
    public Task<ChangeRequestDto> Reject(Guid id, DecideRequest decision, CancellationToken ct) =>
        requests.RejectAsync(id, decision, ct);

    [HttpGet("api/families/{familyId:guid}/audit")]
    public Task<IReadOnlyList<AuditEntryDto>> Audit(Guid familyId, [FromQuery] int take, CancellationToken ct) =>
        audit.GetAsync(familyId, take == 0 ? 200 : take, ct);

    /// <summary>Public address of the site for links in e-mails: App:PublicUrl, or the address this request came to.</summary>
    private string SiteUrl() => config["App:PublicUrl"] ?? $"{Request.Scheme}://{Request.Host}";
}
