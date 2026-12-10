using FamilyTree.Application.Abstractions;
using FamilyTree.Domain;
using Microsoft.AspNetCore.Diagnostics;

namespace FamilyTree.Api.Infrastructure;

/// <summary>
/// Turns business errors into ProblemDetails: the Arabic message in "detail",
/// and a machine-readable "code" when the client needs to react (e.g. EmailNotConfirmed).
/// </summary>
internal sealed class AppExceptionHandler(IProblemDetailsService problemDetails) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken ct)
    {
        var (status, code) = exception switch
        {
            NotFoundException => (StatusCodes.Status404NotFound, null),
            DomainException => (StatusCodes.Status400BadRequest, null),
            UnauthorizedException e => (StatusCodes.Status401Unauthorized, e.Code),
            ForbiddenException e => (StatusCodes.Status403Forbidden, e.Code),
            _ => (0, null),
        };
        if (status == 0) return false;

        context.Response.StatusCode = status;
        var pd = new ProblemDetailsContext
        {
            HttpContext = context,
            Exception = exception,
            ProblemDetails = { Status = status, Detail = exception.Message },
        };
        if (code is not null) pd.ProblemDetails.Extensions["code"] = code;
        return await problemDetails.TryWriteAsync(pd);
    }
}
