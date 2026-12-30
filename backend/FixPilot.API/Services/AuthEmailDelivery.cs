using System.Net;
using System.Net.Mail;

namespace FixPilot.API.Services;

public sealed class AuthEmailDelivery(
    IConfiguration configuration,
    IHostEnvironment environment)
{
    public bool IsAvailable =>
        environment.IsDevelopment() ||
        (!string.IsNullOrWhiteSpace(configuration["Email:Smtp:Host"]) &&
            !string.IsNullOrWhiteSpace(configuration["Email:From"]));

    public async Task<string?> SendActionLinkAsync(
        string email,
        string subject,
        string actionPath,
        string token,
        CancellationToken cancellationToken = default)
    {
        var origin = configuration["Frontend:Origin"] ?? "http://localhost:5173";
        var link = $"{origin.TrimEnd('/')}{actionPath}?token={Uri.EscapeDataString(token)}";
        var host = configuration["Email:Smtp:Host"];
        var from = configuration["Email:From"];
        if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(from))
        {
            if (environment.IsDevelopment())
                return link;
            throw new EmailDeliveryUnavailableException(
                "Email delivery is not configured. Configure Email:Smtp:Host and Email:From.");
        }

        var port = int.TryParse(configuration["Email:Smtp:Port"], out var configuredPort)
            ? configuredPort
            : 587;
        var enableSsl = !bool.TryParse(configuration["Email:Smtp:EnableSsl"], out var configuredSsl) ||
            configuredSsl;
        using var message = new MailMessage(from, email)
        {
            Subject = subject,
            Body = $"<p>Use this secure, one-time link to continue:</p><p><a href=\"{WebUtility.HtmlEncode(link)}\">Continue to FixPilot</a></p><p>If you did not request this, you can ignore this message.</p>",
            IsBodyHtml = true
        };
        using var client = new SmtpClient(host, port)
        {
            EnableSsl = enableSsl,
            UseDefaultCredentials = false
        };
        var username = configuration["Email:Smtp:Username"];
        var password = configuration["Email:Smtp:Password"];
        if (!string.IsNullOrWhiteSpace(username))
            client.Credentials = new NetworkCredential(username, password ?? "");
        await client.SendMailAsync(message, cancellationToken);
        return null;
    }
}

public sealed class EmailDeliveryUnavailableException(string message) : Exception(message)
{
}
