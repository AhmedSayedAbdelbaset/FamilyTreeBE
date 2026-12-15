using FamilyTree.Application.Access;
using FamilyTree.Application.Requests;
using FamilyTree.Application.Services;
using Microsoft.Extensions.DependencyInjection;

namespace FamilyTree.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services) =>
        services
            .AddScoped<EditorGuard>()
            .AddScoped<AuditTrail>()
            .AddScoped<RequestNotifier>()
            .AddScoped<RequestService>()
            .AddScoped<AccessService>()
            .AddScoped<ManagerService>()
            .AddScoped<FamilyService>()
            .AddScoped<PersonService>()
            .AddScoped<IdentificationService>();
}
