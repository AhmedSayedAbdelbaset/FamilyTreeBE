using FamilyTree.Application.Contracts;
using FamilyTree.Application.Services;
using Microsoft.AspNetCore.Mvc;

namespace FamilyTree.Api.Controllers;

[ApiController]
[Route("api/families")]
public class FamiliesController(FamilyService families) : ControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<FamilyDto>> Search([FromQuery] string? name, CancellationToken ct) =>
        families.SearchAsync(name, ct);

    [HttpPost]
    public async Task<ActionResult<CreateFamilyResult>> Create(CreateFamilyRequest request, CancellationToken ct)
    {
        var result = await families.CreateAsync(request, ct);
        return CreatedAtAction(nameof(GetTree), new { id = result.Family.Id }, result);
    }

    [HttpGet("{id:guid}/tree")]
    public Task<FamilyTreeDto> GetTree(Guid id, CancellationToken ct) => families.GetTreeAsync(id, ct);

    [HttpPost("{id:guid}/root-father")]
    public Task<PersonDto> AddRootFather(Guid id, AddRootFatherRequest request, CancellationToken ct) =>
        families.AddRootFatherAsync(id, request, ct);
}
