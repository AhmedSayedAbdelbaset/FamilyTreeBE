using FamilyTree.Application.Abstractions;
using FamilyTree.Infrastructure.Email;
using FamilyTree.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FamilyTree.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("FamilyTree")
            ?? throw new InvalidOperationException("Connection string 'FamilyTree' is missing.");

        services.AddDbContext<FamilyTreeDbContext>(o => o.UseSqlServer(connectionString));
        services.AddScoped<IFamilyTreeDbContext>(sp => sp.GetRequiredService<FamilyTreeDbContext>());

        var email = configuration.GetSection("Email");
        services.Configure<EmailOptions>(email);
        if (email.Get<EmailOptions>()?.IsConfigured == true) services.AddScoped<IEmailSender, SmtpEmailSender>();
        else services.AddScoped<IEmailSender, LoggingEmailSender>();
        return services;
    }
}
