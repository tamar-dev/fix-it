using System.Net;
using System.Net.Mail;
using System.Net.Mime;
using Microsoft.Extensions.Logging;
using SederBabayit.Application;

namespace SederBabayit.Infrastructure.Email;

public sealed class SmtpOptions
{
    public string? Host { get; set; }
    public int Port { get; set; } = 587;
    public string? User { get; set; }
    public string? Password { get; set; }
    /// <summary>For example: "סדר בבית &lt;noreply@example.com&gt;".</summary>
    public string? From { get; set; }
    public bool IsConfigured => !string.IsNullOrWhiteSpace(Host) && !string.IsNullOrWhiteSpace(From);
}

/// <summary>Sends through any SMTP relay with STARTTLS (Resend, SendGrid, Amazon SES, Gmail…).</summary>
public sealed class SmtpEmailSender(SmtpOptions o) : IEmailSender
{
    public async Task SendAsync(string to, string subject, string html, string text, CancellationToken ct)
    {
        using var msg = new MailMessage { From = new MailAddress(o.From!), Subject = subject, SubjectEncoding = System.Text.Encoding.UTF8 };
        msg.To.Add(to);
        msg.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(text, System.Text.Encoding.UTF8, MediaTypeNames.Text.Plain));
        msg.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(html, System.Text.Encoding.UTF8, MediaTypeNames.Text.Html));
        using var client = new SmtpClient(o.Host, o.Port)
        {
            EnableSsl = true,
            Credentials = string.IsNullOrEmpty(o.User) ? null : new NetworkCredential(o.User, o.Password),
            DeliveryMethod = SmtpDeliveryMethod.Network
        };
        await client.SendMailAsync(msg, ct);
    }
}

/// <summary>Used when SMTP is not configured (local development): writes the email to the log.</summary>
public sealed class LogEmailSender(ILogger<LogEmailSender> log) : IEmailSender
{
    public Task SendAsync(string to, string subject, string html, string text, CancellationToken ct)
    {
        log.LogInformation("Email (not sent, SMTP not configured) to {To}: {Subject}\n{Text}", to, subject, text);
        return Task.CompletedTask;
    }
}
