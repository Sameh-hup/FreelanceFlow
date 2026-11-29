using System;
using System.Collections.Generic;
using System.Text;

namespace App.BLL.Interfaces.Services
{
    public interface IEmailService
    {
        Task SendEmailAsync(string toEmail, string subject, string htmlBody);
    }
}
