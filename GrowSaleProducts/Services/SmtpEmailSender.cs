using System.Net;
using System.Net.Mail;
using Microsoft.AspNetCore.Identity.UI.Services;

namespace GrowSaleProducts.Services;

public sealed class SmtpEmailSender(IConfiguration configuration, ILogger<SmtpEmailSender> logger) : IEmailSender
{
    public async Task SendEmailAsync(string email, string subject, string htmlMessage)
    {
        var host = configuration["Email:Smtp:Host"];
        var userName = configuration["Email:Smtp:UserName"];
        var rawPassword = configuration["Email:Smtp:Password"];
        var password = rawPassword?.Replace(" ", "").Trim();
        var from = configuration["Email:From"] ?? userName;
        if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(userName) ||
            string.IsNullOrWhiteSpace(password) || string.IsNullOrWhiteSpace(from))
            throw new InvalidOperationException("SMTP settings are incomplete. Configure Email:Smtp:Host, UserName, Password and Email:From.");

        var fromAddress = new MailAddress(from, "Grow Sale Products");
        var toAddress = new MailAddress(email);
        using var message = new MailMessage(fromAddress, toAddress)
        {
            Subject = subject,
            Body = htmlMessage,
            IsBodyHtml = true
        };

        using var client = new SmtpClient(host, int.TryParse(configuration["Email:Smtp:Port"], out var port) ? port : 587)
        {
            EnableSsl = !bool.TryParse(configuration["Email:Smtp:EnableSsl"], out var ssl) || ssl,
            UseDefaultCredentials = false,
            Credentials = new NetworkCredential(userName, password),
            DeliveryMethod = SmtpDeliveryMethod.Network
        };
        await client.SendMailAsync(message);
        logger.LogInformation("Email sent successfully to {Recipient} with subject '{Subject}'.", email, subject);
    }
}
