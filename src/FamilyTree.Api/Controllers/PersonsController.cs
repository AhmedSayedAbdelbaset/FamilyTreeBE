using FamilyTree.Application.Contracts;
using FamilyTree.Application.Services;
using Microsoft.AspNetCore.Mvc;

namespace FamilyTree.Api.Controllers;

[ApiController]
[Route("api/persons")]
public class PersonsController(PersonService persons) : ControllerBase
{
    [HttpPost]
    public Task<PersonDto> AddSon(AddSonRequest request, CancellationToken ct) => persons.AddSonAsync(request, ct);

    [HttpPost("{id:guid}/lineage")]
    public Task<AddLineageResult> AddLineage(Guid id, AddLineageRequest request, CancellationToken ct) =>
        persons.AddLineageAsync(id, request, ct);

    [HttpPut("{id:guid}")]
    public Task<PersonDto> Update(Guid id, UpdatePersonRequest request, CancellationToken ct) =>
        persons.UpdateAsync(id, request, ct);

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await persons.DeleteAsync(id, ct);
        return NoContent();
    }
}
