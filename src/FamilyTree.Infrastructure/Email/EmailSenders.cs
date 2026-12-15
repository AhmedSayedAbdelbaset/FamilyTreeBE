using System.Net;
using System.Net.Mail;
using FamilyTree.Application.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FamilyTree.Infrastructure.Email;

/// <summary>SMTP settings, from configuration section "Email" (on the host: Email__Host, Email__Password...).</summary>
public sealed class EmailOptions
{
    public string? Host { get; set; }
    public int Port { get; set; } = 587;
    public bool EnableSsl { get; set; } = true;
    public string? UserName { get; set; }
    public string? Password { get; set; }
    /// <summary>Sender address; defaults to UserName.</summary>
    public string? From { get; set; }
    public string FromName { get; set; } = "شجرة العائلة";

    public bool IsConfigured => !string.IsNullOrWhiteSpace(Host);
}

/// <summary>Sends through an SMTP server (e.g. the host's relay or Gmail with an app password).</summary>
internal sealed class SmtpEmailSender(IOptions<EmailOptions> options, ILogger<SmtpEmailSender> logger) : IEmailSender
{
    public async Task SendAsync(IReadOnlyCollection<string> to, string subject, string htmlBody, CancellationToken ct)
    {
        var o = options.Value;
        try
        {
            using var message = new MailMessage
            {
                From = new MailAddress(o.From ?? o.UserName!, o.FromName),
                Subject = subject,
                Body = htmlBody,
                IsBodyHtml = true,
                BodyEncoding = System.Text.Encoding.UTF8,
                SubjectEncoding = System.Text.Encoding.UTF8,
            };
            foreach (var address in to) message.Bcc.Add(address);

            using var client = new SmtpClient(o.Host, o.Port) { EnableSsl = o.EnableSsl, Timeout = 20_000 };
            if (!string.IsNullOrEmpty(o.UserName)) client.Credentials = new NetworkCredential(o.UserName, o.Password);
            await client.SendMailAsync(message, ct);
            logger.LogInformation("Sent \"{Subject}\" to {Count} recipient(s)", subject, to.Count);
        }
        catch (Exception e)
        {
            // A request must not fail because an e-mail could not go out; it is still in the requests page.
            logger.LogError(e, "Could not send \"{Subject}\" to {Recipients}", subject, string.Join(", ", to));
        }
    }
}

/// <summary>Used when no SMTP server is configured (local development): writes the e-mail to the log.</summary>
internal sealed class LoggingEmailSender(ILogger<LoggingEmailSender> logger) : IEmailSender
{
    public Task SendAsync(IReadOnlyCollection<string> to, string subject, string htmlBody, CancellationToken ct)
    {
        logger.LogInformation("E-mail (not sent, no SMTP configured) to {To}: {Subject}\n{Body}", string.Join(", ", to), subject, htmlBody);
        return Task.CompletedTask;
    }
}
