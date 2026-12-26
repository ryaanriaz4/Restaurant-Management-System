using System.Net;
using System.Net.Mail;

namespace RestaurantManagement.Services;

public class EmailService : IEmailService
{
    private readonly IConfiguration _config;

    public EmailService(IConfiguration config)
    {
        _config = config;
    }

    public async Task SendEmailAsync(string toEmail, string subject, string body)
    {
        // Get settings safely
        var emailSettings = _config.GetSection("EmailSettings");
        var host = emailSettings["Host"] ?? "sandbox.smtp.mailtrap.io";
        var portStr = emailSettings["Port"] ?? "2525";
        var senderEmail = emailSettings["Email"] ?? "test@khayyam.com";
        var password = emailSettings["Password"] ?? "";

        var smtpClient = new SmtpClient(host)
        {
            Port = int.Parse(portStr),
            Credentials = new NetworkCredential(senderEmail, password),
            EnableSsl = true,
        };

        var mailMessage = new MailMessage
        {
            From = new MailAddress(senderEmail, "Khayyam Restaurant"),
            Subject = subject,
            Body = body,
            IsBodyHtml = true,
        };
        mailMessage.To.Add(toEmail);

        await smtpClient.SendMailAsync(mailMessage);
    }
}