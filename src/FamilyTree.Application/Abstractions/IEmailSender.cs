namespace FamilyTree.Application.Abstractions;

/// <summary>Sends notification e-mails. Implementations must not throw: a failed e-mail never fails a request.</summary>
public interface IEmailSender
{
    Task SendAsync(IReadOnlyCollection<string> to, string subject, string htmlBody, CancellationToken ct);
}
