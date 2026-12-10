using FamilyTree.Application.Contracts;
using FamilyTree.Application.Services;
using Microsoft.AspNetCore.Mvc;

namespace FamilyTree.Api.Controllers;

/// <summary>Phase-1 "login": find the user in a family by his four-part name.</summary>
[ApiController]
[Route("api/identify")]
public class IdentifyController(IdentificationService identification) : ControllerBase
{
    [HttpPost]
    public Task<IdentifyResult> Identify(IdentifyRequest request, CancellationToken ct) =>
        identification.IdentifyAsync(request, ct);
}
