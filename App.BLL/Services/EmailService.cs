using App.BLL.Interfaces.Services;
using MimeKit;
using MailKit;
using MailKit.Security;
using Microsoft.Extensions.Configuration;

namespace App.BLL.Services
{
    /// <summary>Thrown when the Email:* settings are missing or still placeholders.</summary>
    public class EmailConfigurationException : Exception
    {
        public EmailConfigurationException(string message) : base(message) { }
    }

    public class EmailService : IEmailService
    {
        private const int SmtpTimeoutMs = 30_000;

        private readonly IConfiguration _config;

        public EmailService(IConfiguration config)
        {
            _config = config;
        }

        private static bool IsMissing(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return true;
            var v = value.Trim().ToLowerInvariant();
            return v.StartsWith("put your");
        }

        public async Task SendEmailAsync(string toEmail, string subject, string htmlBody)
        {
            var smtpHost = _config["Email:SmtpHost"];
            if (string.IsNullOrWhiteSpace(smtpHost)) smtpHost = "smtp.gmail.com";

            var portText = _config["Email:SmtpPort"];
            int smtpPort = 587;
            if (!string.IsNullOrWhiteSpace(portText)
                && (!int.TryParse(portText.Trim(), out smtpPort) || smtpPort < 1 || smtpPort > 65535))
            {
                throw new EmailConfigurationException("Email:SmtpPort must be a number between 1 and 65535.");
            }

            var senderEmail = _config["Email:SenderEmail"];
            var password = _config["Email:Password"];
            if (IsMissing(senderEmail))
                throw new EmailConfigurationException("Email:SenderEmail is missing or still a placeholder.");
            if (IsMissing(password))
                throw new EmailConfigurationException("Email:Password is missing or still a placeholder.");

            var senderName = _config["Email:SenderName"];
            if (string.IsNullOrWhiteSpace(senderName)) senderName = "FreelanceFlow";

            MailboxAddress from;
            MailboxAddress to;
            try
            {
                from = new MailboxAddress(senderName, senderEmail!.Trim());
                to = new MailboxAddress("", toEmail.Trim());
            }
            catch (ParseException)
            {
                throw new EmailConfigurationException("Email:SenderEmail or the recipient address is not a valid email address.");
            }

            var message = new MimeMessage();
            message.From.Add(from);
            message.To.Add(to);
            message.Subject = subject;
            message.Body = new BodyBuilder { HtmlBody = htmlBody }.ToMessageBody();

            using var timeout = new CancellationTokenSource(TimeSpan.FromMilliseconds(SmtpTimeoutMs * 2));
            using var client = new MailKit.Net.Smtp.SmtpClient();
            client.Timeout = SmtpTimeoutMs;

            await client.ConnectAsync(smtpHost, smtpPort, SecureSocketOptions.StartTls, timeout.Token);
            try
            {
                await client.AuthenticateAsync(senderEmail!.Trim(), password!, timeout.Token);
                await client.SendAsync(message, timeout.Token);
            }
            finally
            {
                if (client.IsConnected)
                    await client.DisconnectAsync(true); // sends QUIT, then closes
            }
        }
    }
}
