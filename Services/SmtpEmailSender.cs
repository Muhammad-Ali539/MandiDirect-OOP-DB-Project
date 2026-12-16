using System.Net;
using System.Net.Mail;

namespace MandiDirect.Services
{
    public class SmtpEmailSender : IEmailSender
    {
        private readonly IConfiguration _config;

        public SmtpEmailSender(IConfiguration config)
        {
            _config = config;
        }

        public void Send(string toEmail, string subject, string body)
        {
            string host = _config["Email:SmtpHost"] ?? "smtp.gmail.com";
            int port = int.Parse(_config["Email:SmtpPort"] ?? "587");
            string senderAddress = _config["Email:SenderAddress"] ?? "";
            string appPassword = _config["Email:AppPassword"] ?? "";

            using SmtpClient client = new SmtpClient(host, port);
            client.EnableSsl = true;
            client.Credentials = new NetworkCredential(senderAddress, appPassword);

            using MailMessage message = new MailMessage();
            message.From = new MailAddress(senderAddress);
            message.To.Add(toEmail);
            message.Subject = subject;
            message.Body = body;
            message.IsBodyHtml = false;

            client.Send(message);
        }
    }
}
