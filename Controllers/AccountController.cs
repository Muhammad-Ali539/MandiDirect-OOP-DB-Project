using System;
using Microsoft.Data.SqlClient;
using Microsoft.AspNetCore.Http;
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
        [ValidateAntiForgeryToken]
        public IActionResult Login(string email, string password)
        {
            if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
            {
                ViewBag.Error = "Email and password are required.";
                return View();
            }
            User? user = _db.Login(email, password);
            if (user == null)
            {
                ViewBag.Error = "Invalid email or password.";
                return View();
            }

            HttpContext.Session.SetInt32("UserId", user.UserId);
            HttpContext.Session.SetString("UserName", user.FullName);
            HttpContext.Session.SetString("UserEmail", user.Email);
            HttpContext.Session.SetString("UserPhone", user.Phone);
            HttpContext.Session.SetString("UserRole", user.Role);
            HttpContext.Session.SetString("CityArea", user.CityArea);

            return Redirect(user.GetHomePage());
        }

        [HttpGet]
        public IActionResult Register()
        {
            LoadRegistrationData();
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Register(
            string fullName,
            string phone,
            string email,
            string password,
            string securityQuestion,
            string securityAnswer,
            string role,
            string cityArea)
        {
            LoadRegistrationData(cityArea, email);
            if (string.IsNullOrWhiteSpace(fullName) || string.IsNullOrWhiteSpace(phone) ||
                string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password) ||
                string.IsNullOrWhiteSpace(securityAnswer) || string.IsNullOrWhiteSpace(cityArea))
            {
                ViewBag.Error = "All registration fields are required.";
                return View();
            }

            if (password.Length < 6)
            {
                ViewBag.Error = "Password must be at least 6 characters.";
                return View();
            }

            if (role != "Customer" && role != "Zameendar")
            {
                ViewBag.Error = "Only Customer and Zameendar accounts can register.";
                return View();
            }

            if (!_db.IsValidCityArea(cityArea))
            {
                ViewBag.Error = "Please select a hub from the list.";
                return View();
            }

            try
            {
                if (_db.EmailExists(email))
                {
                    ViewBag.EmailAlreadyExists = true;
                    ViewBag.Error = "This email address is already registered. Please sign in or use another email.";
                    return View();
                }

                _db.RegisterUser(fullName, email, password, phone, role, securityQuestion, securityAnswer, cityArea);
                TempData["Success"] = "Account created successfully! Please sign in.";
                return RedirectToAction("Login");
            }
            catch (Exception ex)
            {
                bool emailExists = ex.Message.Contains("already exists", StringComparison.OrdinalIgnoreCase) ||
                    ex is SqlException sqlException && (sqlException.Number == 2601 || sqlException.Number == 2627);
                ViewBag.EmailAlreadyExists = emailExists;
                ViewBag.Error = emailExists
                    ? "This email address is already registered. Please sign in or use another email."
                    : ex.Message;
                return View();
            }
        }

        private void LoadRegistrationData(string? cityArea = null, string? email = null)
        {
            ViewBag.CityNodes = _db.GetCityNodes();
            ViewBag.CityArea = cityArea ?? "";
            ViewBag.Email = email ?? "";
        }

        [HttpGet]
        public IActionResult ForgotPassword()
        {
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult FindAccount(string email)
        {
            string? question = _db.GetSecurityQuestion(email);
            if (question == null)
            {
                ViewBag.Error = "No account found with this email.";
                return View("ForgotPassword");
            }

            ViewBag.Email = email;
            ViewBag.SecurityQuestion = question;
            return View("ForgotPassword");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult ResetPassword(string email, string answer, string newPassword)
        {
            bool ok = _db.ResetPassword(email, answer, newPassword);
            if (!ok)
            {
                ViewBag.Error = "Security answer did not match.";
                ViewBag.Email = email;
                ViewBag.SecurityQuestion = _db.GetSecurityQuestion(email);
                return View("ForgotPassword");
            }

            TempData["Success"] = "Password updated! You can now sign in.";
            return RedirectToAction("Login");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Logout()
        {
            HttpContext.Session.Clear();
            return RedirectToAction("Login");
        }
    }
}