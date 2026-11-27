using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Configuration;
using ToolMesh.Application.Interfaces;

namespace ToolMesh.Infrastructure;

public sealed class SmtpEmailSender(IConfiguration configuration) : IEmailSender
{
    public async Task SendAsync(
        string recipient,
        string subject,
        string htmlBody,
        CancellationToken cancellationToken)
    {
        var host = configuration["Email:Smtp:Host"];
        var fromAddress = configuration["Email:Smtp:From"];
        if (string.IsNullOrWhiteSpace(host) ||
            string.IsNullOrWhiteSpace(fromAddress) ||
            !int.TryParse(configuration["Email:Smtp:Port"], out var port) ||
            port is < 1 or > 65535)
        {
            throw new InvalidOperationException(
                "Email SMTP host, port, and sender address must be configured before sending email.");
        }

        using var message = new MailMessage(
            new MailAddress(fromAddress),
            new MailAddress(recipient))
        {
            Subject = subject,
            Body = htmlBody,
            IsBodyHtml = true,
        };
        using var client = new SmtpClient(host, port)
        {
            EnableSsl = bool.TryParse(configuration["Email:Smtp:EnableSsl"], out var enableSsl) && enableSsl,
            Timeout = 15000,
        };

        var username = configuration["Email:Smtp:Username"];
        var password = configuration["Email:Smtp:Password"];
        if (!string.IsNullOrWhiteSpace(username))
        {
            client.Credentials = new NetworkCredential(username, password ?? string.Empty);
        }

        await client.SendMailAsync(message, cancellationToken);
    }
}
