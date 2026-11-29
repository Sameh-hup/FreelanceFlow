using App.BLL.Interfaces.Services;
using MimeKit;
using MailKit; 
using MailKit.Security;
using Microsoft.Extensions.Configuration;

namespace App.BLL.Services
{
    public class EmailService : IEmailService
    {
        private readonly IConfiguration _config;

        public EmailService(IConfiguration config)
        {
            _config = config;
        }

        public async Task SendEmailAsync(string toEmail, string subject, string htmlBody)
        {
            var smtpHost = _config["Email:SmtpHost"] ?? "smtp.gmail.com";
            var smtpPort = _config["Email:SmtpPort"] ?? "587";
            var senderEmail = _config["Email:SenderEmail"]!;
            var senderName = _config["Email:SenderName"] ?? "FreelanceFlow";
            var password = _config["Email:Password"]!;

            var message = new MimeMessage();
            message.From.Add(new MailboxAddress(senderName, senderEmail));
            message.To.Add(new MailboxAddress("",toEmail));
            message.Subject=subject;

            var bodyBuilder = new BodyBuilder()
            {
                HtmlBody = htmlBody
            };
            message.Body = bodyBuilder.ToMessageBody();

            using var client = new MailKit.Net.Smtp.SmtpClient();
            await client.ConnectAsync(smtpHost,int.Parse(smtpPort),SecureSocketOptions.StartTls);

            await client.AuthenticateAsync(senderEmail,password);

            await client.SendAsync(message);

            await client.DisconnectAsync(true);
        }
    }
}
