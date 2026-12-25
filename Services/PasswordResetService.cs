using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using MandiDirect.Data;
using MandiDirect.Models;
using Microsoft.AspNetCore.Identity;

namespace MandiDirect.Services
{
    public class PasswordResetService
    {
        private readonly DbHelper _db;
        private readonly IEmailSender _emailSender;
        private readonly IPasswordHasher<User> _passwordHasher;

        public PasswordResetService(
            DbHelper db,
            IEmailSender emailSender,
            IPasswordHasher<User> passwordHasher)
        {
            _db = db;
            _emailSender = emailSender;
            _passwordHasher = passwordHasher;
        }

        public bool IsValidEmail(string email)
        {
            if (string.IsNullOrWhiteSpace(email))
                return false;

            try
            {
                MailAddress address = new MailAddress(email.Trim());
                return string.Equals(address.Address, email.Trim(), StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        public bool IsValidPassword(string password)
        {
            return !string.IsNullOrWhiteSpace(password) && password.Length >= 6;
        }

        public PasswordResetSendResult SendCode(string email)
        {
            string code = RandomNumberGenerator.GetInt32(1000000).ToString("D6");
            byte[] saltBytes = RandomNumberGenerator.GetBytes(32);
            string salt = Convert.ToHexString(saltBytes).ToLowerInvariant();
            string codeHash = HashCode(code, salt);

            int result = _db.CreatePasswordResetCode(email.Trim(), codeHash, salt);
            if (result != 1)
                return PasswordResetSendResult.Ok;

            string subject = "MandiDirect Password Reset Code";
            string body =
                $"Your MandiDirect password reset code is: {code}{Environment.NewLine}" +
                "This code expires in 10 minutes. If you did not ask for it, ignore this email.";

            try
            {
                _emailSender.Send(email.Trim(), subject, body);
                return PasswordResetSendResult.Sent;
            }
            catch
            {
                return PasswordResetSendResult.EmailFailed;
            }
        }

        public int VerifyAndReset(string email, string code, string newPassword)
        {
            string passwordHash = _passwordHasher.HashPassword(new Customer(), newPassword);
            return _db.VerifyAndResetPassword(email.Trim(), code, passwordHash);
        }

        private static string HashCode(string code, string salt)
        {
            string value = salt + "|" + code;
            byte[] hash = SHA256.HashData(Encoding.Unicode.GetBytes(value));
            return Convert.ToHexString(hash).ToLowerInvariant();
        }
    }

    public enum PasswordResetSendResult
    {
        Sent,
        Ok,
        EmailFailed
    }
}
