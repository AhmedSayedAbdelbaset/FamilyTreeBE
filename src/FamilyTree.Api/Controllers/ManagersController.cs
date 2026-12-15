using FamilyTree.Application.Access;
using FamilyTree.Application.Contracts;
using Microsoft.AspNetCore.Mvc;

namespace FamilyTree.Api.Controllers;

/// <summary>Branch managers of a family. Owner only.</summary>
[ApiController]
[Route("api/families/{familyId:guid}/managers")]
public class ManagersController(ManagerService managers) : ControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<BranchManagerDto>> List(Guid familyId, CancellationToken ct) => managers.ListAsync(familyId, ct);

    /// <summary>The response carries the manager's code once, for the owner to pass on.</summary>
    [HttpPost]
    public Task<ManagerCodeResult> Add(Guid familyId, AddManagerRequest request, CancellationToken ct) =>
        managers.AddAsync(familyId, request, ct);

    [HttpPut("{managerId:guid}/branches")]
    public Task<BranchManagerDto> SetBranches(Guid familyId, Guid managerId, SetBranchesRequest request, CancellationToken ct) =>
        managers.SetBranchesAsync(familyId, managerId, request, ct);

    [HttpPost("{managerId:guid}/code")]
    public Task<ManagerCodeResult> ResetCode(Guid familyId, Guid managerId, CancellationToken ct) =>
        managers.ResetCodeAsync(familyId, managerId, ct);

    [HttpPut("{managerId:guid}/email")]
    public Task<BranchManagerDto> ChangeEmail(Guid familyId, Guid managerId, ChangeEmailRequest request, CancellationToken ct) =>
        managers.ChangeEmailAsync(familyId, managerId, request, ct);

    [HttpDelete("{managerId:guid}")]
    public async Task<IActionResult> Remove(Guid familyId, Guid managerId, CancellationToken ct)
    {
        await managers.RemoveAsync(familyId, managerId, ct);
        return NoContent();
    }
}
