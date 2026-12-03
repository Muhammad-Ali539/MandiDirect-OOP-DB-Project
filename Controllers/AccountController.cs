using System;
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
        public IActionResult Login(string email, string password)
        {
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
            return View();
        }

        [HttpPost]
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
            try
            {
                _db.RegisterUser(fullName, email, password, phone, role, securityQuestion, securityAnswer, cityArea);
                TempData["Success"] = "Account created successfully! Please sign in.";
                return RedirectToAction("Login");
            }
            catch (Exception ex)
            {
                ViewBag.Error = ex.Message;
                return View();
            }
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
                ViewBag.Error = "No account found with this email.";
                return View("ForgotPassword");
            }

            ViewBag.Email = email;
            ViewBag.SecurityQuestion = question;
            return View("ForgotPassword");
        }

        [HttpPost]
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

        public IActionResult Logout()
        {
            HttpContext.Session.Clear();
            return RedirectToAction("Login");
        }
    }
}