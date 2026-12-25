using System;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using MandiDirect.Data;
using MandiDirect.Models;
using MandiDirect.Services;
using Microsoft.Extensions.Logging;
using System.Text.RegularExpressions;

namespace MandiDirect.Controllers
{
    public class AccountController : Controller
    {
        private readonly DbHelper _db;
        private readonly PasswordResetService _passwordResetService;
        private readonly ILogger<AccountController> _logger;

        public AccountController(
            DbHelper db,
            PasswordResetService passwordResetService,
            ILogger<AccountController> logger)
        {
            _db = db;
            _passwordResetService = passwordResetService;
            _logger = logger;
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
            string role,
            string cityArea,
            string? farmLocation,
            string? produceTypes,
            string? yearsFarmingExperience)
        {
            LoadRegistrationData(cityArea, email, role, farmLocation, produceTypes, yearsFarmingExperience);
            if (string.IsNullOrWhiteSpace(fullName) || string.IsNullOrWhiteSpace(phone) ||
                string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password) ||
                string.IsNullOrWhiteSpace(cityArea))
            {
                ViewBag.Error = "All registration fields are required.";
                return View();
            }

            if (password.Length < 6)
            {
                ViewBag.Error = "Password must be at least 6 characters.";
                return View();
            }

            int yearsOfExperience = 0;
            if (role == "Zameendar" &&
                (string.IsNullOrWhiteSpace(farmLocation) || farmLocation.Trim().Length > 150 ||
                 string.IsNullOrWhiteSpace(produceTypes) || produceTypes.Trim().Length > 500 ||
                 !int.TryParse(yearsFarmingExperience, out yearsOfExperience) || yearsOfExperience < 0))
            {
                ViewBag.Error = "Enter a farm location, produce types, and zero or more years of farming experience.";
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

                Zameendar? farmerDetails = role == "Zameendar"
                    ? new Zameendar
                    {
                        FarmLocation = farmLocation!.Trim(),
                        ProduceTypes = produceTypes!.Trim(),
                        YearsFarmingExperience = yearsOfExperience
                    }
                    : null;
                _db.RegisterUser(fullName, email, password, phone, role, cityArea, farmerDetails);
                TempData["Success"] = role == "Zameendar"
                    ? "Farmer registration request sent to Admin. You can sign in after approval."
                    : "Account created successfully! Please sign in.";
                return RedirectToAction("Login");
            }
            catch (Exception ex)
            {
                bool emailExists = ex is BusinessRuleException businessRuleException
                    && businessRuleException.Message.Contains("already exists", StringComparison.OrdinalIgnoreCase);
                ViewBag.EmailAlreadyExists = emailExists;
                ViewBag.Error = emailExists
                    ? "This email address is already registered. Please sign in or use another email."
                    : ControllerErrorHandler.GetUserMessage(
                        ex, _logger, ControllerContext.ActionDescriptor.ActionName);
                return View();
            }
        }

        private void LoadRegistrationData(
            string? cityArea = null,
            string? email = null,
            string? role = null,
            string? farmLocation = null,
            string? produceTypes = null,
            string? yearsFarmingExperience = null)
        {
            ViewBag.CityNodes = _db.GetCityNodes();
            ViewBag.CityArea = cityArea ?? "";
            ViewBag.Email = email ?? "";
            ViewBag.Role = role ?? "Customer";
            ViewBag.FarmLocation = farmLocation ?? "";
            ViewBag.ProduceTypes = produceTypes ?? "";
            ViewBag.YearsFarmingExperience = yearsFarmingExperience ?? "";
        }

        [HttpGet]
        public IActionResult ForgotPassword()
        {
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult SendCode(string email)
        {
            if (!_passwordResetService.IsValidEmail(email))
            {
                ViewBag.Error = "Please enter a valid email address.";
                return View("ForgotPassword");
            }

            PasswordResetSendResult result = _passwordResetService.SendCode(email);
            if (result == PasswordResetSendResult.EmailFailed)
            {
                ViewBag.Error = "The code could not be sent. Please try again later.";
                return View("ForgotPassword");
            }

            HttpContext.Session.SetString("PasswordResetEmail", email.Trim());
            TempData["ResetCodeMessage"] =
                "If this email is registered, a code has been sent.";
            return RedirectToAction("ResetPassword");
        }

        [HttpGet]
        public IActionResult ResetPassword()
        {
            string? email = HttpContext.Session.GetString("PasswordResetEmail");
            if (string.IsNullOrEmpty(email))
                return RedirectToAction("ForgotPassword");

            ViewBag.Message = TempData["ResetCodeMessage"];
            return View("ResetPassword");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult ResetPassword(string code, string newPassword, string confirmPassword)
        {
            string? email = HttpContext.Session.GetString("PasswordResetEmail");
            if (string.IsNullOrEmpty(email))
                return RedirectToAction("ForgotPassword");

            if (string.IsNullOrWhiteSpace(code) || !Regex.IsMatch(code, @"^\d{6}$"))
            {
                ViewBag.Error = "The code must be exactly 6 digits.";
                return View("ResetPassword");
            }

            if (!_passwordResetService.IsValidPassword(newPassword))
            {
                ViewBag.Error = "Password must be at least 6 characters.";
                return View("ResetPassword");
            }

            if (!string.Equals(newPassword, confirmPassword, StringComparison.Ordinal))
            {
                ViewBag.Error = "Passwords do not match.";
                return View("ResetPassword");
            }

            int result = _passwordResetService.VerifyAndReset(email, code, newPassword);
            if (result == 1)
            {
                HttpContext.Session.Remove("PasswordResetEmail");
                return View("ResetPasswordSuccess");
            }

            ViewBag.Error = result switch
            {
                2 => "The code is incorrect.",
                3 => "The code is invalid or has expired.",
                4 => "Too many wrong attempts. Request a new code.",
                _ => "The password could not be reset."
            };
            return View("ResetPassword");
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