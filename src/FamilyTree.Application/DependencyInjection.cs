using FamilyTree.Application.Access;
using FamilyTree.Application.Services;
using Microsoft.Extensions.DependencyInjection;

namespace FamilyTree.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services) =>
        services
            .AddScoped<EditorGuard>()
            .AddScoped<AccessService>()
            .AddScoped<ManagerService>()
            .AddScoped<FamilyService>()
            .AddScoped<PersonService>()
            .AddScoped<IdentificationService>();
}
