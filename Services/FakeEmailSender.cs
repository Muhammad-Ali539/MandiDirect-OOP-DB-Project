namespace MandiDirect.Services
{
    public class FakeEmailSender : IEmailSender
    {
        private readonly IWebHostEnvironment _environment;

        public FakeEmailSender(IWebHostEnvironment environment)
        {
            _environment = environment;
        }

        public void Send(string toEmail, string subject, string body)
        {
            string folder = Path.Combine(_environment.ContentRootPath, "FakeInbox");
            Directory.CreateDirectory(folder);

            string fileName = $"email-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.txt";
            string filePath = Path.Combine(folder, fileName);
            string content =
                $"To: {toEmail}{Environment.NewLine}" +
                $"Subject: {subject}{Environment.NewLine}{Environment.NewLine}" +
                body;

            File.WriteAllText(filePath, content);
        }
    }
}
