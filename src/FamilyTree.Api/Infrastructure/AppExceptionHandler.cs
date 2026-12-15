using FamilyTree.Application.Abstractions;
using FamilyTree.Domain;
using Microsoft.AspNetCore.Diagnostics;

namespace FamilyTree.Api.Infrastructure;

/// <summary>
/// Turns business errors into ProblemDetails responses with the Arabic message in "detail"
/// and, for access errors, a machine-readable "code".
/// </summary>
internal sealed class AppExceptionHandler(IProblemDetailsService problemDetails) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken ct)
    {
        var status = exception switch
        {
            NotFoundException => StatusCodes.Status404NotFound,
            AccessDeniedException => StatusCodes.Status403Forbidden,
            DomainException => StatusCodes.Status400BadRequest,
            _ => 0,
        };
        if (status == 0) return false;

        context.Response.StatusCode = status;
        var details = new ProblemDetailsContext
        {
            HttpContext = context,
            Exception = exception,
            ProblemDetails = { Status = status, Detail = exception.Message },
        };
        if (exception is AccessDeniedException denied) details.ProblemDetails.Extensions["code"] = denied.Code;
        return await problemDetails.TryWriteAsync(details);
    }
}
