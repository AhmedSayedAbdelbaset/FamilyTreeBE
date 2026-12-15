using FamilyTree.Api.Access;
using FamilyTree.Application.Access;
using FamilyTree.Application.Contracts;
using FamilyTree.Application.Services;
using Microsoft.AspNetCore.Mvc;

namespace FamilyTree.Api.Controllers;

[ApiController]
[Route("api/families")]
public class FamiliesController(FamilyService families, PersonService persons, AccessService access, AccessTokens tokens) : ControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<FamilyDto>> Search([FromQuery] string? name, CancellationToken ct) =>
        families.SearchAsync(name, ct);

    /// <summary>Creates a tree. The creator becomes its owner and gets the secret code once.</summary>
    [HttpPost]
    public async Task<ActionResult<CreateFamilyResponse>> Create(CreateFamilyRequest request, CancellationToken ct)
    {
        var result = await families.CreateAsync(request, ct);
        var response = new CreateFamilyResponse(result.Family, result.PersonId, result.Code,
            await AccessResponse.FromAsync(result.Grant, tokens, access, ct));
        return CreatedAtAction(nameof(GetTree), new { id = result.Family.Id }, response);
    }

    [HttpGet("{id:guid}/tree")]
    public Task<FamilyTreeDto> GetTree(Guid id, CancellationToken ct) => families.GetTreeAsync(id, ct);

    [HttpPost("{id:guid}/root-father")]
    public Task<PersonDto> AddRootFather(Guid id, AddRootFatherRequest request, CancellationToken ct) =>
        families.AddRootFatherAsync(id, request, ct);

    [HttpGet("{id:guid}/deleted")]
    public Task<IReadOnlyList<DeletedPersonDto>> Deleted(Guid id, CancellationToken ct) => persons.GetDeletedAsync(id, ct);

    [HttpGet("{id:guid}/settings")]
    public Task<OwnerSettingsDto> Settings(Guid id, CancellationToken ct) => families.GetOwnerSettingsAsync(id, ct);

    [HttpPut("{id:guid}/settings/email")]
    public Task<OwnerSettingsDto> ChangeEmail(Guid id, ChangeEmailRequest request, CancellationToken ct) =>
        families.ChangeOwnerEmailAsync(id, request, ct);
}

public record CreateFamilyResponse(FamilyDto Family, Guid PersonId, string Code, AccessResponse Access);
