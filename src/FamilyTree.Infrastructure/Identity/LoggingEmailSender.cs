using FamilyTree.Application.Auth;
using Microsoft.Extensions.Logging;

namespace FamilyTree.Infrastructure.Identity;

/// <summary>Development email sender: writes the email (with its link) to the log instead of sending it.</summary>
public sealed class LoggingEmailSender(ILogger<LoggingEmailSender> logger) : IEmailSender
{
    public Task SendAsync(string to, string subject, string htmlBody, CancellationToken ct)
    {
        logger.LogWarning("📧 Email to {To}\nSubject: {Subject}\n{Body}", to, subject, htmlBody);
        return Task.CompletedTask;
    }
}
