using System.Data;
using System.Net.Mail;
using System.Globalization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using MandiDirect.Data;
using MandiDirect.Models;
using MandiDirect.Services;

namespace MandiDirect.Controllers
{
    public class AdminManageController : Controller
    {
        private readonly DbHelper _db;
        private readonly ILogger<AdminManageController> _logger;

        public AdminManageController(DbHelper db, ILogger<AdminManageController> logger)
        {
            _db = db;
            _logger = logger;
        }

        private bool IsLoggedIn()
        {
            int? userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null)
                return false;

            if (_db.IsUserActive(userId.Value))
                return true;

            HttpContext.Session.Clear();
            return false;
        }

        private IActionResult? RequireAdmin()
        {
            if (!IsLoggedIn())
                return RedirectToAction("Login", "Account");

            if (HttpContext.Session.GetString("UserRole") != "Admin")
                return StatusCode(StatusCodes.Status403Forbidden);

            return null;
        }

        private void LoadPage(string activePage)
        {
            ViewBag.ActivePage = activePage;
            ViewBag.UserId = HttpContext.Session.GetInt32("UserId") ?? 0;
            ViewBag.UserName = HttpContext.Session.GetString("UserName") ?? "";
            ViewBag.UserRole = HttpContext.Session.GetString("UserRole") ?? "";
            DataTable notifications = _db.GetNotifications();
            ViewBag.Notifications = notifications;
            int userId = HttpContext.Session.GetInt32("UserId") ?? 0;
            int unreadMessageCount = _db.GetUnreadMessageCount(userId);
            ViewBag.UnreadMessageCount = unreadMessageCount;
            ViewBag.NotificationCount = notifications.Rows.Count
                + _db.GetUnreadAnnouncementCount(userId, "Admin");
        }

        private void SetPageData(DataTable rows, string? search, int pageNumber)
        {
            int totalRows = rows.Rows.Count == 0 ? 0 : Convert.ToInt32(rows.Rows[0]["TotalRows"]);
            ViewBag.Search = search ?? "";
            ViewBag.PageNumber = pageNumber;
            ViewBag.TotalPages = Math.Max(1, (int)Math.Ceiling(totalRows / 20.0));
        }

        [HttpGet]
        public IActionResult Hubs(string? search = null, int page = 1)
        {
            var accessError = RequireAdmin();
            if (accessError != null) return accessError;
            LoadPage("ManageHubs");
            DataTable hubs = _db.GetManagedHubs(search, Math.Max(1, page));
            ViewBag.Hubs = hubs;
            SetPageData(hubs, search, Math.Max(1, page));
            return View();
        }

        [HttpGet]
        public IActionResult AddHub()
        {
            var accessError = RequireAdmin();
            if (accessError != null) return accessError;
            LoadPage("ManageHubs");
            ViewBag.Managers = _db.GetAvailableNodeManagers(null);
            return View("HubForm", new HubForm());
        }

        [HttpGet]
        public IActionResult EditHub(int id)
        {
            var accessError = RequireAdmin();
            if (accessError != null) return accessError;
            DataRow? hub = _db.GetManagedHub(id);
            if (hub == null)
            {
                TempData["Error"] = "The hub was not found.";
                return RedirectToAction("Hubs");
            }

            LoadPage("ManageHubs");
            ViewBag.Managers = _db.GetAvailableNodeManagers(id);
            return View("HubForm", new HubForm
            {
                NodeId = id,
                CityName = hub["CityName"].ToString() ?? "",
                AreaName = hub["AreaName"].ToString() ?? "",
                ManagerId = hub["ManagerID"] == DBNull.Value ? 0 : Convert.ToInt32(hub["ManagerID"]),
                OpenTime = hub["OpenTime"].ToString() ?? "07:00",
                CloseTime = hub["CloseTime"].ToString() ?? "15:00",
                DaysOpen = hub["DaysOpen"].ToString() ?? "Whole Week"
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult CreateHub(HubForm form)
        {
            var accessError = RequireAdmin();
            if (accessError != null) return accessError;
            if (!IsValidHub(form, out TimeSpan openTime, out TimeSpan closeTime))
            {
                TempData["Error"] = "Enter a city, area, available Node Manager, opening and closing times, and days open.";
                return RedirectToAction("AddHub");
            }

            try
            {
                _db.AddHub(form.CityName, form.AreaName, form.ManagerId, openTime, closeTime, form.DaysOpen);
                TempData["Success"] = "Hub added successfully.";
            }
            catch (Exception ex)
            {
                TempData["Error"] = ControllerErrorHandler.GetUserMessage(
                    ex, _logger, ControllerContext.ActionDescriptor.ActionName);
            }
            return RedirectToAction("Hubs");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult UpdateHub(HubForm form)
        {
            var accessError = RequireAdmin();
            if (accessError != null) return accessError;
            if (form.NodeId <= 0 || !IsValidHub(form, out TimeSpan openTime, out TimeSpan closeTime))
            {
                TempData["Error"] = "Enter valid hub details and an available Node Manager.";
                return RedirectToAction("EditHub", new { id = form.NodeId });
            }

            try
            {
                _db.UpdateHub(form.NodeId, form.CityName, form.AreaName, form.ManagerId,
                    openTime, closeTime, form.DaysOpen);
                TempData["Success"] = "Hub updated successfully.";
            }
            catch (Exception ex)
            {
                TempData["Error"] = ControllerErrorHandler.GetUserMessage(
                    ex, _logger, ControllerContext.ActionDescriptor.ActionName);
            }
            return RedirectToAction("Hubs");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult DeleteHub(int id)
        {
            var accessError = RequireAdmin();
            if (accessError != null) return accessError;
            try
            {
                _db.DeleteHub(id);
                TempData["Success"] = "Hub deactivated successfully.";
            }
            catch (Exception ex)
            {
                TempData["Error"] = ControllerErrorHandler.GetUserMessage(
                    ex, _logger, ControllerContext.ActionDescriptor.ActionName);
            }
            return RedirectToAction("Hubs");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult RestoreHub(int id)
        {
            var accessError = RequireAdmin();
            if (accessError != null) return accessError;
            try
            {
                _db.RestoreHub(id);
                TempData["Success"] = "Hub restored successfully.";
            }
            catch (Exception ex)
            {
                TempData["Error"] = ControllerErrorHandler.GetUserMessage(
                    ex, _logger, ControllerContext.ActionDescriptor.ActionName);
            }
            return RedirectToAction("Hubs");
        }

        private static bool IsValidHub(HubForm form, out TimeSpan openTime, out TimeSpan closeTime)
        {
            bool validOpen = TimeSpan.TryParseExact(form.OpenTime, @"hh\:mm",
                CultureInfo.InvariantCulture, out openTime);
            bool validClose = TimeSpan.TryParseExact(form.CloseTime, @"hh\:mm",
                CultureInfo.InvariantCulture, out closeTime);
            return !string.IsNullOrWhiteSpace(form.CityName) && form.CityName.Trim().Length <= 50
                && !string.IsNullOrWhiteSpace(form.AreaName) && form.AreaName.Trim().Length <= 80
                && form.ManagerId > 0
                && !string.IsNullOrWhiteSpace(form.DaysOpen) && form.DaysOpen.Trim().Length <= 50
                && validOpen && validClose && closeTime > openTime;
        }

        [HttpGet]
        public IActionResult Produce(string? search = null, int page = 1)
        {
            var accessError = RequireAdmin();
            if (accessError != null) return accessError;
            LoadPage("ManageProduce");
            DataTable produce = _db.GetManagedProduce(search, Math.Max(1, page));
            ViewBag.Produce = produce;
            SetPageData(produce, search, Math.Max(1, page));
            return View();
        }

        [HttpGet]
        public IActionResult EditProduce(int id)
        {
            var accessError = RequireAdmin();
            if (accessError != null) return accessError;
            DataRow? produce = _db.GetManagedProduceItem(id);
            if (produce == null)
            {
                TempData["Error"] = "The produce item was not found.";
                return RedirectToAction("Produce");
            }

            LoadPage("ManageProduce");
            ViewBag.Categories = _db.GetCategories();
            return View("ProduceForm", new ProduceForm
            {
                ProduceId = id,
                ProduceName = produce["ProduceName"].ToString() ?? "",
                CategoryId = Convert.ToInt32(produce["CategoryID"]),
                ImageUrl = produce["ImageUrl"].ToString() ?? "",
                Description = produce["Description"].ToString() ?? "",
                FarmPricePerKg = Convert.ToDecimal(produce["FarmPricePerKg"]),
                RetailPricePerKg = Convert.ToDecimal(produce["RetailPricePerKg"])
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult UpdateProduce(ProduceForm form)
        {
            var accessError = RequireAdmin();
            if (accessError != null) return accessError;
            if (form.ProduceId <= 0 || !IsValidProduce(form))
            {
                TempData["Error"] = "Enter valid produce details and positive prices (retail must exceed farm price).";
                return RedirectToAction("EditProduce", new { id = form.ProduceId });
            }

            try
            {
                _db.UpdateProduce(form.ProduceId, form.ProduceName, form.CategoryId,
                    form.ImageUrl, form.Description, form.FarmPricePerKg, form.RetailPricePerKg);
                TempData["Success"] = "Produce and current prices updated. Price history was preserved.";
            }
            catch (Exception ex)
            {
                TempData["Error"] = ControllerErrorHandler.GetUserMessage(
                    ex, _logger, ControllerContext.ActionDescriptor.ActionName);
            }
            return RedirectToAction("Produce");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult DeleteProduce(int id)
        {
            var accessError = RequireAdmin();
            if (accessError != null) return accessError;
            try
            {
                _db.DeleteProduce(id);
                TempData["Success"] = "Produce deactivated successfully.";
            }
            catch (Exception ex)
            {
                TempData["Error"] = ControllerErrorHandler.GetUserMessage(
                    ex, _logger, ControllerContext.ActionDescriptor.ActionName);
            }
            return RedirectToAction("Produce");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult RestoreProduce(int id)
        {
            var accessError = RequireAdmin();
            if (accessError != null) return accessError;
            try
            {
                _db.RestoreProduce(id);
                TempData["Success"] = "Produce restored successfully.";
            }
            catch (Exception ex)
            {
                TempData["Error"] = ControllerErrorHandler.GetUserMessage(
                    ex, _logger, ControllerContext.ActionDescriptor.ActionName);
            }
            return RedirectToAction("Produce");
        }

        private static bool IsValidProduce(ProduceForm form)
        {
            bool validImageUrl = Uri.TryCreate(form.ImageUrl, UriKind.Absolute, out Uri? imageUri)
                && (imageUri.Scheme == Uri.UriSchemeHttp || imageUri.Scheme == Uri.UriSchemeHttps);
            return !string.IsNullOrWhiteSpace(form.ProduceName) && form.ProduceName.Trim().Length <= 80
                && form.CategoryId > 0
                && validImageUrl && form.ImageUrl.Trim().Length <= 300
                && !string.IsNullOrWhiteSpace(form.Description) && form.Description.Trim().Length <= 500
                && form.FarmPricePerKg > 0
                && form.RetailPricePerKg > form.FarmPricePerKg;
        }

        [HttpGet]
        public IActionResult Users(string? search = null, int page = 1)
        {
            var accessError = RequireAdmin();
            if (accessError != null) return accessError;
            LoadPage("ManageUsers");
            DataTable users = _db.GetManagedUsers(search, Math.Max(1, page));
            ViewBag.Users = users;
            SetPageData(users, search, Math.Max(1, page));
            return View();
        }

        [HttpGet]
        public IActionResult FarmerApprovals(string? search = null, int page = 1)
        {
            var accessError = RequireAdmin();
            if (accessError != null) return accessError;
            LoadPage("FarmerApprovals");
            DataTable users = _db.GetManagedUsers(search, Math.Max(1, page), "Pending");
            ViewBag.Users = users;
            ViewBag.FarmerApprovalQueue = true;
            SetPageData(users, search, Math.Max(1, page));
            return View("Users");
        }

        [HttpGet]
        public IActionResult AddUser()
        {
            var accessError = RequireAdmin();
            if (accessError != null) return accessError;
            LoadUserForm();
            return View("UserForm", new ManagedUserForm());
        }

        [HttpGet]
        public IActionResult EditUser(int id)
        {
            var accessError = RequireAdmin();
            if (accessError != null) return accessError;
            DataRow? user = _db.GetManagedUser(id);
            if (user == null)
            {
                TempData["Error"] = "The user was not found.";
                return RedirectToAction("Users");
            }

            LoadUserForm();
            return View("UserForm", new ManagedUserForm
            {
                UserId = id,
                FullName = user["FullName"].ToString() ?? "",
                Email = user["Email"].ToString() ?? "",
                Phone = user["Phone"].ToString() ?? "",
                Role = user["Role"].ToString() ?? "",
                CityArea = user["CityArea"].ToString() ?? ""
            });
        }

        private void LoadUserForm()
        {
            LoadPage("ManageUsers");
            ViewBag.Hubs = _db.GetCityNodes();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult CreateUser(ManagedUserForm form)
        {
            var accessError = RequireAdmin();
            if (accessError != null) return accessError;
            if (!IsValidUser(form, true))
            {
                TempData["Error"] = "Enter a name, valid email, phone, active hub, Admin or NodeManager role, and password of at least 6 characters.";
                return RedirectToAction("AddUser");
            }

            try
            {
                _db.AddManagedUser(form.FullName, form.Email, form.Password, form.Phone,
                    form.Role, form.CityArea);
                TempData["Success"] = "User created successfully.";
            }
            catch (Exception ex)
            {
                TempData["Error"] = ControllerErrorHandler.GetUserMessage(
                    ex, _logger, ControllerContext.ActionDescriptor.ActionName);
            }
            return RedirectToAction("Users");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult UpdateUser(ManagedUserForm form)
        {
            var accessError = RequireAdmin();
            if (accessError != null) return accessError;
            if (form.UserId <= 0 || !IsValidUser(form, false))
            {
                TempData["Error"] = "Enter a name, phone number, and active hub.";
                return RedirectToAction("EditUser", new { id = form.UserId });
            }

            try
            {
                _db.UpdateManagedUser(form.UserId, form.FullName, form.Phone, form.CityArea);
                TempData["Success"] = "User details updated successfully.";
            }
            catch (Exception ex)
            {
                TempData["Error"] = ControllerErrorHandler.GetUserMessage(
                    ex, _logger, ControllerContext.ActionDescriptor.ActionName);
            }
            return RedirectToAction("Users");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult SetUserActive(int id, bool isActive)
        {
            var accessError = RequireAdmin();
            if (accessError != null) return accessError;
            int adminId = HttpContext.Session.GetInt32("UserId") ?? 0;
            if (!isActive && id == adminId)
            {
                TempData["Error"] = "You cannot deactivate your own account.";
                return RedirectToAction("Users");
            }

            try
            {
                _db.SetManagedUserActive(id, isActive, adminId);
                TempData["Success"] = isActive ? "User activated successfully." : "User deactivated successfully.";
            }
            catch (Exception ex)
            {
                TempData["Error"] = ControllerErrorHandler.GetUserMessage(
                    ex, _logger, ControllerContext.ActionDescriptor.ActionName);
            }
            return RedirectToAction("Users");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult ReviewFarmerRegistration(int id, bool? approve)
        {
            var accessError = RequireAdmin();
            if (accessError != null) return accessError;
            if (id <= 0 || !approve.HasValue)
            {
                TempData["Error"] = "Select a farmer request and choose approve or reject.";
                return RedirectToAction("FarmerApprovals");
            }

            try
            {
                _db.ReviewFarmerRegistration(id, approve.Value);
                TempData["Success"] = approve.Value
                    ? "Farmer registration approved. The account can now sign in."
                    : "Farmer registration rejected.";
            }
            catch (Exception ex)
            {
                TempData["Error"] = ControllerErrorHandler.GetUserMessage(
                    ex, _logger, ControllerContext.ActionDescriptor.ActionName);
            }

            return RedirectToAction("FarmerApprovals");
        }

        private bool IsValidUser(ManagedUserForm form, bool requirePassword)
        {
            bool validEmail;
            try
            {
                validEmail = new MailAddress(form.Email).Address == form.Email.Trim();
            }
            catch (FormatException)
            {
                validEmail = false;
            }

            return !string.IsNullOrWhiteSpace(form.FullName) && form.FullName.Trim().Length <= 100
                && validEmail && form.Email.Trim().Length <= 100
                && !string.IsNullOrWhiteSpace(form.Phone) && form.Phone.Trim().Length <= 20
                && (!requirePassword || form.Role == "Admin" || form.Role == "NodeManager")
                && !string.IsNullOrWhiteSpace(form.CityArea)
                && (!requirePassword || !string.IsNullOrWhiteSpace(form.Password) && form.Password.Length >= 6);
        }

        [HttpGet]
        public IActionResult Announcements()
        {
            var accessError = RequireAdmin();
            if (accessError != null) return accessError;
            LoadPage("ManageAnnouncements");
            ViewBag.Announcements = _db.GetManagedAnnouncements();
            return View();
        }

        [HttpGet]
        public IActionResult EditAnnouncement(int id)
        {
            var accessError = RequireAdmin();
            if (accessError != null) return accessError;
            DataRow? announcement = _db.GetManagedAnnouncement(id);
            if (announcement == null)
            {
                TempData["Error"] = "The announcement was not found.";
                return RedirectToAction("Announcements");
            }

            LoadPage("ManageAnnouncements");
            return View("AnnouncementForm", new AnnouncementForm
            {
                AnnouncementId = id,
                Title = announcement["Title"].ToString() ?? "",
                MessageText = announcement["MessageText"].ToString() ?? "",
                Audience = announcement["Audience"].ToString() ?? "Everyone"
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult UpdateAnnouncement(AnnouncementForm form)
        {
            var accessError = RequireAdmin();
            if (accessError != null) return accessError;
            if (form.AnnouncementId <= 0 || !IsValidAnnouncement(form))
            {
                TempData["Error"] = "Enter a title, message, and valid audience.";
                return RedirectToAction("EditAnnouncement", new { id = form.AnnouncementId });
            }

            try
            {
                _db.UpdateAnnouncement(form.AnnouncementId, form.Title, form.MessageText, form.Audience);
                TempData["Success"] = "Announcement updated successfully.";
            }
            catch (Exception ex)
            {
                TempData["Error"] = ControllerErrorHandler.GetUserMessage(
                    ex, _logger, ControllerContext.ActionDescriptor.ActionName);
            }
            return RedirectToAction("Announcements");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult DeleteAnnouncement(int id)
        {
            var accessError = RequireAdmin();
            if (accessError != null) return accessError;
            try
            {
                _db.DeleteAnnouncement(id);
                TempData["Success"] = "Announcement deleted successfully.";
            }
            catch (Exception ex)
            {
                TempData["Error"] = ControllerErrorHandler.GetUserMessage(
                    ex, _logger, ControllerContext.ActionDescriptor.ActionName);
            }
            return RedirectToAction("Announcements");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult SetAnnouncementActive(int id, bool isActive)
        {
            var accessError = RequireAdmin();
            if (accessError != null) return accessError;
            try
            {
                _db.SetAnnouncementActive(id, isActive);
                TempData["Success"] = isActive
                    ? "Announcement activated successfully."
                    : "Announcement switched off successfully.";
            }
            catch (Exception ex)
            {
                TempData["Error"] = ControllerErrorHandler.GetUserMessage(
                    ex, _logger, ControllerContext.ActionDescriptor.ActionName);
            }
            return RedirectToAction("Announcements");
        }

        private static bool IsValidAnnouncement(AnnouncementForm form)
        {
            return !string.IsNullOrWhiteSpace(form.Title) && form.Title.Trim().Length <= 100
                && !string.IsNullOrWhiteSpace(form.MessageText) && form.MessageText.Trim().Length <= 1000
                && (form.Audience == "Farmers" || form.Audience == "Customers" || form.Audience == "Everyone");
        }
    }
}
