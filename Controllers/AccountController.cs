using Microsoft.AspNetCore.Mvc;
using MandiDirect.Data;
using MandiDirect.Models;

namespace MandiDirect.Controllers
{
    public class AccountController : Controller
    {
        private readonly DbHelper _db;

        public AccountController(DbHelper db)
        {
            _db = db;
        }

        [HttpGet]
        public IActionResult Login()
        {
            return View();
        }

        [HttpPost]
        public IActionResult Login(string email, string password)
        {
            User? user = _db.Login(email, password);
            if (user == null)
            {
                ViewBag.Error = "Invalid email or password. Please try again.";
                return View();
            }

            HttpContext.Session.SetInt32("UserId", user.UserId);
            HttpContext.Session.SetString("UserName", user.FullName);
            HttpContext.Session.SetString("UserRole", user.Role);

            return Redirect(user.GetHomePage());
        }

        [HttpGet]
        public IActionResult ForgotPassword()
        {
            return View();
        }

        [HttpPost]
        public IActionResult FindAccount(string email)
        {
            string? question = _db.GetSecurityQuestion(email);
            if (question == null)
            {
                ViewBag.Error = "No account found with that email.";
                return View("ForgotPassword");
            }

            ViewBag.Email = email;
            ViewBag.SecurityQuestion = question;
            return View("ForgotPassword");
        }

        [HttpPost]
        public IActionResult ResetPassword(string email, string answer, string newPassword)
        {
            bool updated = _db.ResetPassword(email, answer, newPassword);
            if (!updated)
            {
                ViewBag.Error = "Security answer did not match.";
                ViewBag.Email = email;
                ViewBag.SecurityQuestion = _db.GetSecurityQuestion(email);
                return View("ForgotPassword");
            }

            TempData["Success"] = "Password reset successfully! Please login with your new password.";
            return RedirectToAction("Login");
        }

        public IActionResult Logout()
        {
            HttpContext.Session.Clear();
            return RedirectToAction("Login");
        }
    }
}