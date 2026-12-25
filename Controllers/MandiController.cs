using System;
using System.Data;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using MandiDirect.Data;
using MandiDirect.Models;
using MandiDirect.Services;

namespace MandiDirect.Controllers
{
    public class MandiController : Controller
    {
        private readonly DbHelper _db;
        private readonly ILogger<MandiController> _logger;

        public MandiController(DbHelper db, ILogger<MandiController> logger)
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

        private bool HasRole(params string[] roles)
        {
            string role = HttpContext.Session.GetString("UserRole") ?? "";
            return Array.Exists(roles, r => r == role);
        }

        private IActionResult? RequireLoginAndRole(params string[] roles)
        {
            if (!IsLoggedIn())
                return RedirectToAction("Login", "Account");

            if (!HasRole(roles))
                return RedirectToAction("Dashboard");

            return null;
        }

        private static int GetTotalRows(DataTable rows)
        {
            return rows.Rows.Count == 0 ? 0 : Convert.ToInt32(rows.Rows[0]["TotalRows"]);
        }

        private static int GetTotalPages(DataTable rows)
        {
            return Math.Max(1, (int)Math.Ceiling(GetTotalRows(rows) / 20.0));
        }

        private static string NormalizeOrderStatus(string? status)
        {
            return status == "ReadyForPickup" || status == "Completed"
                || status == "Cancelled" || status == "All"
                ? status
                : "Active";
        }

        private void LoadLayoutData(string activePage)
        {
            ViewBag.ActivePage = activePage;
            int userId = HttpContext.Session.GetInt32("UserId") ?? 0;
            ViewBag.UserId = userId;
            ViewBag.UserName = HttpContext.Session.GetString("UserName") ?? "";
            ViewBag.UserEmail = HttpContext.Session.GetString("UserEmail") ?? "";
            ViewBag.UserPhone = HttpContext.Session.GetString("UserPhone") ?? "";
            ViewBag.UserRole = HttpContext.Session.GetString("UserRole") ?? "";
            ViewBag.CityArea = HttpContext.Session.GetString("CityArea") ?? "";
            string role = HttpContext.Session.GetString("UserRole") ?? "";
            DataTable notifications = role == "Admin" || role == "NodeManager"
                ? _db.GetNotifications()
                : new DataTable();
            ViewBag.Notifications = notifications;
            int unreadMessageCount = _db.GetUnreadMessageCount(userId);
            ViewBag.UnreadMessageCount = unreadMessageCount;
            ViewBag.NotificationCount = notifications.Rows.Count
                + _db.GetUnreadAnnouncementCount(userId, role);
        }

        [HttpGet]
        public IActionResult Dashboard()
        {
            if (!IsLoggedIn()) return RedirectToAction("Login", "Account");
            LoadLayoutData("Dashboard");

            int userId = HttpContext.Session.GetInt32("UserId") ?? 0;
            string role = HttpContext.Session.GetString("UserRole") ?? "";

            ViewBag.CustomerOrders = _db.GetCustomerOrders(userId);
            ViewBag.Batches = role == "Zameendar"
                ? _db.SearchFarmerBatches(userId, null, 1)
                : role == "NodeManager"
                    ? _db.SearchManagerBatches(userId, null, 1)
                    : new DataTable();
            if (role == "Customer")
                ViewBag.LatestOrder = _db.GetLatestCustomerOrder(userId);
            if (role == "Admin")
            {
                ViewBag.ProfitKpi = _db.GetProfitKpi();
                ViewBag.NodeSales = _db.GetNodeSalesKpi();
                ViewBag.AdminStats = _db.GetAdminDashboardCounts();
                ViewBag.LowStockAlerts = _db.GetNewestOpenLowStockAlerts();
            }

            return View();
        }

        [HttpGet]
        public IActionResult HubLocations()
        {
            if (!IsLoggedIn()) return RedirectToAction("Login", "Account");
            LoadLayoutData("HubLocations");
            ViewBag.CityNodes = _db.GetCityNodes();
            return View();
        }

        [HttpGet]
        public IActionResult Profile()
        {
            if (!IsLoggedIn()) return RedirectToAction("Login", "Account");
            LoadLayoutData("Profile");
            ViewBag.CityNodes = _db.GetCityNodes();
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult UpdateProfile(string fullName, string phone, string cityArea)
        {
            var accessError = RequireLoginAndRole("Customer", "Zameendar", "NodeManager", "Admin");
            if (accessError != null) return accessError;

            if (string.IsNullOrWhiteSpace(fullName) || string.IsNullOrWhiteSpace(phone) ||
                string.IsNullOrWhiteSpace(cityArea) || !_db.IsValidCityArea(cityArea))
            {
                TempData["Error"] = "Name and phone are required. Select a hub from the list.";
                return RedirectToAction("Profile");
            }

            int userId = HttpContext.Session.GetInt32("UserId") ?? 0;

            _db.UpdateProfile(userId, fullName, phone, cityArea);
            HttpContext.Session.SetString("UserName", fullName.Trim());
            HttpContext.Session.SetString("UserPhone", phone.Trim());
            HttpContext.Session.SetString("CityArea", cityArea.Trim());

            TempData["Success"] = "Profile updated successfully!";
            return RedirectToAction("Profile");
        }

        [HttpGet]
        public IActionResult Shop(int nodeId = 1, int categoryId = 0, string keyword = "")
        {
            var accessError = RequireLoginAndRole("Customer");
            if (accessError != null) return accessError;
            LoadLayoutData("Shop");

            ViewBag.NodeId = nodeId;
            ViewBag.CategoryId = categoryId;
            ViewBag.Keyword = keyword;
            ViewBag.CityNodes = _db.GetCityNodes();

            ViewBag.Produce = !string.IsNullOrWhiteSpace(keyword)
                ? _db.SearchProduce(nodeId, keyword)
                : _db.SearchProduce(nodeId, categoryId);

            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult PlaceOrder(int nodeId, int produceId, decimal qtyKg, string paymentMethod)
        {
            var accessError = RequireLoginAndRole("Customer");
            if (accessError != null) return accessError;
            if (nodeId <= 0 || produceId <= 0 || qtyKg <= 0 ||
                (paymentMethod != "Card" && paymentMethod != "MobileWallet"))
            {
                TempData["Error"] = "Please select a valid hub, product, quantity and payment method.";
                return RedirectToAction("Shop", new { nodeId });
            }
            int customerId = HttpContext.Session.GetInt32("UserId") ?? 0;

            try
            {
                IPayment payment = paymentMethod == "MobileWallet" ? new WalletPayment() : new CardPayment();

                DataTable items = _db.SearchProduce(nodeId, 0);
                decimal unitPrice = 0;
                foreach (DataRow r in items.Rows)
                {
                    if (Convert.ToInt32(r["ProduceID"]) == produceId)
                    {
                        unitPrice = Convert.ToDecimal(r["RetailPricePerKg"]);
                        break;
                    }
                }

                if (!payment.ProcessPayment(unitPrice * qtyKg, out string payMsg))
                {
                    TempData["Error"] = payMsg;
                    return RedirectToAction("Shop", new { nodeId });
                }

                var (orderId, _) = _db.PlaceOrder(customerId, nodeId, produceId, qtyKg, payment.PaymentType);
                TempData["Success"] = payMsg;
                return RedirectToAction("Receipt", new { orderId });
            }
            catch (Exception ex)
            {
                TempData["Error"] = ControllerErrorHandler.GetUserMessage(
                    ex, _logger, ControllerContext.ActionDescriptor.ActionName);
                return RedirectToAction("Shop", new { nodeId });
            }
        }

        [HttpGet]
        public IActionResult Receipt(int orderId)
        {
            var accessError = RequireLoginAndRole("Customer");
            if (accessError != null) return accessError;
            LoadLayoutData("MyOrders");

            int customerId = HttpContext.Session.GetInt32("UserId") ?? 0;
            DataRow? receipt = _db.GetReceiptDetails(orderId, customerId);
            if (receipt == null) return RedirectToAction("MyOrders");

            ViewBag.Receipt = receipt;
            return View();
        }

        [HttpGet]
        public IActionResult MyOrders(string? search = null, string? status = null, int page = 1)
        {
            var accessError = RequireLoginAndRole("Customer");
            if (accessError != null) return accessError;
            LoadLayoutData("MyOrders");

            int customerId = HttpContext.Session.GetInt32("UserId") ?? 0;
            int currentPage = Math.Max(1, page);
            string currentStatus = NormalizeOrderStatus(status);
            DataTable orders = _db.SearchCustomerOrders(customerId, currentStatus, search, currentPage);
            ViewBag.Orders = orders;
            ViewBag.Search = search ?? "";
            ViewBag.Status = currentStatus;
            ViewBag.PageNumber = currentPage;
            ViewBag.TotalPages = GetTotalPages(orders);
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult CancelOrder(int orderId)
        {
            var accessError = RequireLoginAndRole("Customer");
            if (accessError != null) return accessError;

            int customerId = HttpContext.Session.GetInt32("UserId") ?? 0;
            try
            {
                _db.CancelOrder(orderId, customerId);
                TempData["Success"] = $"Order #{orderId} was cancelled.";
            }
            catch (Exception ex)
            {
                TempData["Error"] = ControllerErrorHandler.GetUserMessage(
                    ex, _logger, ControllerContext.ActionDescriptor.ActionName);
            }
            return RedirectToAction("MyOrders");
        }

        [HttpGet]
        public IActionResult SupplyBatches(string? search = null, int page = 1)
        {
            var accessError = RequireLoginAndRole("Zameendar");
            if (accessError != null) return accessError;
            LoadLayoutData("SupplyBatches");

            int zameendarId = HttpContext.Session.GetInt32("UserId") ?? 0;
            int currentPage = Math.Max(1, page);
            DataTable batches = _db.SearchFarmerBatches(zameendarId, search, currentPage);
            ViewBag.Batches = batches;
            ViewBag.CityNodes = _db.GetFarmerBatchHubs();
            ViewBag.ProduceItems = _db.GetProduceItems();
            ViewBag.Search = search ?? "";
            ViewBag.PageNumber = currentPage;
            ViewBag.TotalPages = GetTotalPages(batches);
            return View();
        }

        [HttpGet]
        public IActionResult ProductRequests()
        {
            var accessError = RequireLoginAndRole("Zameendar");
            if (accessError != null) return accessError;
            LoadLayoutData("ProductRequests");

            int farmerId = HttpContext.Session.GetInt32("UserId") ?? 0;
            ViewBag.Categories = _db.GetCategories();
            ViewBag.Requests = _db.GetProductRequests(farmerId, false);
            ViewBag.PendingRequestCount = _db.GetPendingProductRequestCount(farmerId);
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult SubmitProductRequest(string produceName, int categoryId, string imageUrl,
            string description, decimal farmPricePerKg, decimal retailPricePerKg)
        {
            var accessError = RequireLoginAndRole("Zameendar");
            if (accessError != null) return accessError;
            if (string.IsNullOrWhiteSpace(produceName) || string.IsNullOrWhiteSpace(imageUrl) ||
                string.IsNullOrWhiteSpace(description) || categoryId <= 0 ||
                produceName.Trim().Length > 80 || imageUrl.Trim().Length > 300 ||
                description.Trim().Length > 500 ||
                farmPricePerKg <= 0 || retailPricePerKg <= 0 || retailPricePerKg <= farmPricePerKg ||
                !Uri.TryCreate(imageUrl, UriKind.Absolute, out Uri? imageUri) ||
                (imageUri.Scheme != Uri.UriSchemeHttp && imageUri.Scheme != Uri.UriSchemeHttps))
            {
                TempData["Error"] = "Enter a name, category, valid image URL, description, and prices (retail price must be higher).";
                return RedirectToAction("ProductRequests");
            }

            try
            {
                int farmerId = HttpContext.Session.GetInt32("UserId") ?? 0;
                _db.SubmitProductRequest(farmerId, produceName, categoryId, imageUrl, description,
                    farmPricePerKg, retailPricePerKg);
                TempData["Success"] = "Produce request sent to Admin for approval.";
            }
            catch (Exception ex)
            {
                TempData["Error"] = ControllerErrorHandler.GetUserMessage(
                    ex, _logger, ControllerContext.ActionDescriptor.ActionName);
            }
            return RedirectToAction("ProductRequests");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult CancelProductRequest(int requestId)
        {
            var accessError = RequireLoginAndRole("Zameendar");
            if (accessError != null) return accessError;
            if (requestId <= 0)
            {
                TempData["Error"] = "Select a valid produce request.";
                return RedirectToAction("ProductRequests");
            }

            try
            {
                int farmerId = HttpContext.Session.GetInt32("UserId") ?? 0;
                _db.CancelProductRequest(requestId, farmerId);
                TempData["Success"] = "Produce request cancelled. One pending request slot is now available.";
            }
            catch (Exception ex)
            {
                TempData["Error"] = ControllerErrorHandler.GetUserMessage(
                    ex, _logger, ControllerContext.ActionDescriptor.ActionName);
            }
            return RedirectToAction("ProductRequests");
        }

        [HttpGet]
        public IActionResult AdminProductRequests()
        {
            var accessError = RequireLoginAndRole("Admin");
            if (accessError != null) return accessError;
            LoadLayoutData("AdminProductRequests");
            ViewBag.Requests = _db.GetProductRequests(0, true);
            ViewBag.PendingRequestCount = _db.GetPendingAdminProductRequestCount();
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult ReviewProductRequest(int requestId, bool approve, string adminNote = "")
        {
            var accessError = RequireLoginAndRole("Admin");
            if (accessError != null) return accessError;
            if (requestId <= 0 || adminNote.Trim().Length > 300)
            {
                TempData["Error"] = "Select a valid request and keep the Admin note under 300 characters.";
                return RedirectToAction("AdminProductRequests");
            }
            try
            {
                int adminId = HttpContext.Session.GetInt32("UserId") ?? 0;
                _db.ReviewProductRequest(requestId, adminId, approve, adminNote);
                TempData["Success"] = approve ? "Produce request approved and added to the catalog." : "Produce request rejected.";
            }
            catch (Exception ex)
            {
                TempData["Error"] = ControllerErrorHandler.GetUserMessage(
                    ex, _logger, ControllerContext.ActionDescriptor.ActionName);
            }
            return RedirectToAction("AdminProductRequests");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult AddBatch(int nodeId, int produceId, decimal suppliedKg, DateTime harvestDate, DateTime expiryDate)
        {
            var accessError = RequireLoginAndRole("Zameendar");
            if (accessError != null) return accessError;
            if (nodeId < 0 || produceId <= 0 || suppliedKg <= 0 ||
                harvestDate > DateTime.Today || expiryDate <= harvestDate)
            {
                TempData["Error"] = "Please enter valid batch details.";
                return RedirectToAction("SupplyBatches");
            }
            int zameendarId = HttpContext.Session.GetInt32("UserId") ?? 0;

            try
            {
                if (nodeId == 0)
                {
                    int batchesCreated = _db.AddSupplyBatchForAllHubs(
                        zameendarId, produceId, suppliedKg, harvestDate, expiryDate);
                    TempData["Success"] = $"Harvest batch submitted to {batchesCreated} active hubs.";
                }
                else
                {
                    _db.AddSupplyBatch(zameendarId, nodeId, produceId, suppliedKg, harvestDate, expiryDate);
                    TempData["Success"] = "Harvest batch submitted to hub.";
                }
            }
            catch (Exception ex)
            {
                TempData["Error"] = ControllerErrorHandler.GetUserMessage(
                    ex, _logger, ControllerContext.ActionDescriptor.ActionName);
            }
            return RedirectToAction("SupplyBatches");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult DeleteBatch(int batchId)
        {
            var accessError = RequireLoginAndRole("Zameendar");
            if (accessError != null) return accessError;
            if (batchId <= 0)
            {
                TempData["Error"] = "Select a valid batch.";
                return RedirectToAction("SupplyBatches");
            }

            try
            {
                int zameendarId = HttpContext.Session.GetInt32("UserId") ?? 0;
                _db.DeleteSupplyBatch(batchId, zameendarId);
                TempData["Success"] = $"Batch #{batchId} was deleted.";
            }
            catch (Exception ex)
            {
                TempData["Error"] = ControllerErrorHandler.GetUserMessage(
                    ex, _logger, ControllerContext.ActionDescriptor.ActionName);
            }
            return RedirectToAction("SupplyBatches");
        }

        [HttpGet]
        public IActionResult NodeOperations(
            string? search = null,
            string? status = null,
            int page = 1,
            string? batchSearch = null,
            int batchPage = 1)
        {
            var accessError = RequireLoginAndRole("NodeManager");
            if (accessError != null) return accessError;
            LoadLayoutData("NodeOperations");

            int managerId = HttpContext.Session.GetInt32("UserId") ?? 0;
            int currentPage = Math.Max(1, page);
            int currentBatchPage = Math.Max(1, batchPage);
            string currentStatus = NormalizeOrderStatus(status);
            DataTable orders = _db.SearchManagerOrders(managerId, currentStatus, search, currentPage);
            DataTable batches = _db.SearchManagerBatches(managerId, batchSearch, currentBatchPage);
            ViewBag.Orders = orders;
            ViewBag.Batches = batches;
            ViewBag.PendingBatches = _db.GetPendingManagerBatches(managerId);
            ViewBag.CityNodes = _db.GetManagerHub(managerId);
            ViewBag.Search = search ?? "";
            ViewBag.Status = currentStatus;
            ViewBag.PageNumber = currentPage;
            ViewBag.TotalPages = GetTotalPages(orders);
            ViewBag.BatchSearch = batchSearch ?? "";
            ViewBag.BatchPageNumber = currentBatchPage;
            ViewBag.BatchTotalPages = GetTotalPages(batches);
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult VerifyReceipt(string receiptCode, int nodeId)
        {
            var accessError = RequireLoginAndRole("NodeManager");
            if (accessError != null) return accessError;
            if (string.IsNullOrWhiteSpace(receiptCode) || nodeId <= 0)
            {
                TempData["Error"] = "Please enter a receipt code and city hub.";
                return RedirectToAction("NodeOperations");
            }
            try
            {
                int managerId = HttpContext.Session.GetInt32("UserId") ?? 0;
                _db.VerifyReceipt(receiptCode, nodeId, managerId);
                TempData["Success"] = $"Receipt {receiptCode.ToUpper()} verified! Order marked Collected.";
            }
            catch (Exception ex)
            {
                TempData["Error"] = ControllerErrorHandler.GetUserMessage(
                    ex, _logger, ControllerContext.ActionDescriptor.ActionName);
            }
            return RedirectToAction("NodeOperations");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult ApproveBatch(int batchId)
        {
            var accessError = RequireLoginAndRole("NodeManager");
            if (accessError != null) return accessError;
            if (batchId <= 0)
            {
                TempData["Error"] = "Please enter a valid batch number.";
                return RedirectToAction("NodeOperations");
            }
            try
            {
                int managerId = HttpContext.Session.GetInt32("UserId") ?? 0;
                _db.ApproveBatch(batchId, managerId);
                TempData["Success"] = $"Batch #{batchId} approved and added to stock.";
            }
            catch (Exception ex)
            {
                TempData["Error"] = ControllerErrorHandler.GetUserMessage(
                    ex, _logger, ControllerContext.ActionDescriptor.ActionName);
            }
            return RedirectToAction("NodeOperations");
        }

        [HttpGet]
        public IActionResult AdminReports(string? search = null, string? status = null, int page = 1)
        {
            var accessError = RequireLoginAndRole("Admin");
            if (accessError != null) return accessError;
            LoadLayoutData("AdminReports");

            ViewBag.ProfitKpi = _db.GetProfitKpi();
            ViewBag.NodeSales = _db.GetNodeSalesKpi();
            int currentPage = Math.Max(1, page);
            string currentStatus = NormalizeOrderStatus(status);
            DataTable orders = _db.GetAdminOrders(currentStatus, search, currentPage);
            ViewBag.CurrentOrders = orders;
            ViewBag.Search = search ?? "";
            ViewBag.Status = currentStatus;
            ViewBag.PageNumber = currentPage;
            ViewBag.TotalPages = GetTotalPages(orders);
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult CancelOrderByAdmin(int orderId)
        {
            var accessError = RequireLoginAndRole("Admin");
            if (accessError != null) return accessError;

            try
            {
                _db.CancelOrderByAdmin(orderId);
                TempData["Success"] = $"Order #{orderId} was cancelled.";
            }
            catch (Exception ex)
            {
                TempData["Error"] = ControllerErrorHandler.GetUserMessage(
                    ex, _logger, ControllerContext.ActionDescriptor.ActionName);
            }
            return RedirectToAction("AdminReports");
        }

        [HttpGet]
        public IActionResult Messages()
        {
            if (!IsLoggedIn()) return RedirectToAction("Login", "Account");
            int userId = HttpContext.Session.GetInt32("UserId") ?? 0;
            string role = HttpContext.Session.GetString("UserRole") ?? "";
            _db.MarkUserMessagesRead(userId);
            LoadLayoutData("Messages");

            ViewBag.Messages = _db.GetUserMessages(userId, role);
            ViewBag.MessageContacts = role == "Admin" ? _db.GetMessageContacts() : new DataTable();
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult SendMessage(int receiverId, string subject, string messageText)
        {
            if (!IsLoggedIn())
                return RedirectToAction("Login", "Account");

            if (string.IsNullOrWhiteSpace(subject) || subject.Length > 100
                || string.IsNullOrWhiteSpace(messageText) || messageText.Length > 500)
            {
                TempData["Error"] = "Subject and message are required (subject up to 100 characters, message up to 500 characters).";
                return RedirectToAction("Messages");
            }
            int senderId = HttpContext.Session.GetInt32("UserId") ?? 0;

            try
            {
                _db.SendMessage(senderId, receiverId, subject, messageText);
                TempData["Success"] = "Message sent!";
            }
            catch (Exception ex)
            {
                TempData["Error"] = ControllerErrorHandler.GetUserMessage(
                    ex, _logger, ControllerContext.ActionDescriptor.ActionName);
            }
            return RedirectToAction("Messages");
        }

        [HttpGet]
        public IActionResult Notifications()
        {
            if (!IsLoggedIn()) return RedirectToAction("Login", "Account");
            string role = HttpContext.Session.GetString("UserRole") ?? "";
            int userId = HttpContext.Session.GetInt32("UserId") ?? 0;
            _db.MarkAnnouncementsRead(userId, role);
            LoadLayoutData("Notifications");
            ViewBag.Announcements = _db.GetAnnouncements(role);
            ViewBag.UnreadMessages = _db.GetUnreadMessages(userId);
            return View();
        }

        [HttpGet]
        public IActionResult UnreadNotificationCount()
        {
            if (!IsLoggedIn()) return Unauthorized();

            int userId = HttpContext.Session.GetInt32("UserId") ?? 0;
            string role = HttpContext.Session.GetString("UserRole") ?? "";
            int alertCount = role == "Admin" || role == "NodeManager"
                ? _db.GetNotifications().Rows.Count
                : 0;
            int messageCount = _db.GetUnreadMessageCount(userId);
            int announcementCount = _db.GetUnreadAnnouncementCount(userId, role);
            return Json(new
            {
                count = alertCount + announcementCount,
                supportMessageCount = messageCount
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult MarkNotificationsRead()
        {
            var accessError = RequireLoginAndRole("Admin", "NodeManager");
            if (accessError != null) return accessError;
            _db.MarkNotificationsRead();
            TempData["Success"] = "Inventory alerts marked as read.";
            return RedirectToAction("Notifications");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult CreateAnnouncement(string title, string messageText, string audience)
        {
            var accessError = RequireLoginAndRole("Admin");
            if (accessError != null) return accessError;
            if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(messageText) ||
                title.Trim().Length > 100 || messageText.Trim().Length > 1000 ||
                (audience != "Farmers" && audience != "Customers" && audience != "Everyone"))
            {
                TempData["Error"] = "Enter a valid audience, announcement title (up to 100 characters), and message (up to 1000 characters).";
                return RedirectToAction("Notifications");
            }

            try
            {
                int adminId = HttpContext.Session.GetInt32("UserId") ?? 0;
                _db.CreateAnnouncement(adminId, title, messageText, audience);
                TempData["Success"] = $"Announcement published to {audience}.";
            }
            catch (Exception ex)
            {
                TempData["Error"] = ControllerErrorHandler.GetUserMessage(
                    ex, _logger, ControllerContext.ActionDescriptor.ActionName);
            }
            return RedirectToAction("Notifications");
        }
    }
}