using System;
using System.Data;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using MandiDirect.Data;
using MandiDirect.Models;

namespace MandiDirect.Controllers
{
    public class MandiController : Controller
    {
        private readonly DbHelper _db;

        public MandiController(DbHelper db)
        {
            _db = db;
        }

        private bool IsLoggedIn()
        {
            return HttpContext.Session.GetInt32("UserId") != null;
        }

        private void LoadLayoutData(string activePage)
        {
            ViewBag.ActivePage = activePage;
            ViewBag.UserId = HttpContext.Session.GetInt32("UserId") ?? 0;
            ViewBag.UserName = HttpContext.Session.GetString("UserName") ?? "";
            ViewBag.UserEmail = HttpContext.Session.GetString("UserEmail") ?? "";
            ViewBag.UserPhone = HttpContext.Session.GetString("UserPhone") ?? "";
            ViewBag.UserRole = HttpContext.Session.GetString("UserRole") ?? "";
            ViewBag.CityArea = HttpContext.Session.GetString("CityArea") ?? "";
            ViewBag.Notifications = _db.GetNotifications();
        }

        [HttpGet]
        public IActionResult Dashboard()
        {
            if (!IsLoggedIn()) return RedirectToAction("Login", "Account");
            LoadLayoutData("Dashboard");

            int userId = HttpContext.Session.GetInt32("UserId") ?? 0;
            string role = HttpContext.Session.GetString("UserRole") ?? "";

            ViewBag.ProfitKpi = _db.GetProfitKpi();
            ViewBag.NodeSales = _db.GetNodeSalesKpi();
            ViewBag.CustomerOrders = _db.GetCustomerOrders(userId);
            ViewBag.Batches = _db.GetSupplyBatches();
            ViewBag.MessageCount = _db.GetUserMessages(userId, role).Rows.Count;

            return View();
        }

        [HttpGet]
        public IActionResult Profile()
        {
            if (!IsLoggedIn()) return RedirectToAction("Login", "Account");
            LoadLayoutData("Profile");
            return View();
        }

        [HttpPost]
        public IActionResult UpdateProfile(string fullName, string phone, string cityArea)
        {
            if (!IsLoggedIn()) return RedirectToAction("Login", "Account");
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
            if (!IsLoggedIn()) return RedirectToAction("Login", "Account");
            LoadLayoutData("Shop");

            ViewBag.NodeId = nodeId;
            ViewBag.CategoryId = categoryId;
            ViewBag.Keyword = keyword;

            ViewBag.Produce = !string.IsNullOrWhiteSpace(keyword)
                ? _db.SearchProduce(nodeId, keyword)
                : _db.SearchProduce(nodeId, categoryId);

            return View();
        }

        [HttpPost]
        public IActionResult PlaceOrder(int nodeId, int produceId, decimal qtyKg, string paymentMethod)
        {
            if (!IsLoggedIn()) return RedirectToAction("Login", "Account");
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
                TempData["Error"] = ex.Message;
                return RedirectToAction("Shop", new { nodeId });
            }
        }

        [HttpGet]
        public IActionResult Receipt(int orderId)
        {
            if (!IsLoggedIn()) return RedirectToAction("Login", "Account");
            LoadLayoutData("MyOrders");

            DataRow? receipt = _db.GetReceiptDetails(orderId);
            if (receipt == null) return RedirectToAction("MyOrders");

            ViewBag.Receipt = receipt;
            return View();
        }

        [HttpGet]
        public IActionResult MyOrders()
        {
            if (!IsLoggedIn()) return RedirectToAction("Login", "Account");
            LoadLayoutData("MyOrders");

            int customerId = HttpContext.Session.GetInt32("UserId") ?? 0;
            ViewBag.Orders = _db.GetCustomerOrders(customerId);
            return View();
        }

        [HttpGet]
        public IActionResult SupplyBatches()
        {
            if (!IsLoggedIn()) return RedirectToAction("Login", "Account");
            LoadLayoutData("SupplyBatches");

            ViewBag.Batches = _db.GetSupplyBatches();
            return View();
        }

        [HttpPost]
        public IActionResult AddBatch(int nodeId, int produceId, decimal suppliedKg, DateTime harvestDate, DateTime expiryDate)
        {
            if (!IsLoggedIn()) return RedirectToAction("Login", "Account");
            int zameendarId = HttpContext.Session.GetInt32("UserId") ?? 0;

            try
            {
                _db.AddSupplyBatch(zameendarId, nodeId, produceId, suppliedKg, harvestDate, expiryDate);
                TempData["Success"] = "Harvest batch submitted to hub.";
            }
            catch (Exception ex)
            {
                TempData["Error"] = ex.Message;
            }
            return RedirectToAction("SupplyBatches");
        }

        [HttpGet]
        public IActionResult NodeOperations()
        {
            if (!IsLoggedIn()) return RedirectToAction("Login", "Account");
            LoadLayoutData("NodeOperations");

            ViewBag.Batches = _db.GetSupplyBatches();
            return View();
        }

        [HttpPost]
        public IActionResult VerifyReceipt(string receiptCode, int nodeId)
        {
            if (!IsLoggedIn()) return RedirectToAction("Login", "Account");
            try
            {
                _db.VerifyReceipt(receiptCode, nodeId);
                TempData["Success"] = $"Receipt {receiptCode.ToUpper()} verified! Order marked Collected.";
            }
            catch (Exception ex)
            {
                TempData["Error"] = ex.Message;
            }
            return RedirectToAction("NodeOperations");
        }

        [HttpPost]
        public IActionResult ApproveBatch(int batchId)
        {
            if (!IsLoggedIn()) return RedirectToAction("Login", "Account");
            try
            {
                _db.ApproveBatch(batchId);
                TempData["Success"] = $"Batch #{batchId} approved and added to stock.";
            }
            catch (Exception ex)
            {
                TempData["Error"] = ex.Message;
            }
            return RedirectToAction("NodeOperations");
        }

        [HttpGet]
        public IActionResult AdminReports()
        {
            if (!IsLoggedIn()) return RedirectToAction("Login", "Account");
            LoadLayoutData("AdminReports");

            ViewBag.ProfitKpi = _db.GetProfitKpi();
            ViewBag.NodeSales = _db.GetNodeSalesKpi();
            return View();
        }

        [HttpGet]
        public IActionResult Messages()
        {
            if (!IsLoggedIn()) return RedirectToAction("Login", "Account");
            LoadLayoutData("Messages");

            int userId = HttpContext.Session.GetInt32("UserId") ?? 0;
            string role = HttpContext.Session.GetString("UserRole") ?? "";
            ViewBag.Messages = _db.GetUserMessages(userId, role);
            return View();
        }

        [HttpPost]
        public IActionResult SendMessage(int receiverId, string subject, string messageText)
        {
            if (!IsLoggedIn()) return RedirectToAction("Login", "Account");
            int senderId = HttpContext.Session.GetInt32("UserId") ?? 0;

            _db.SendMessage(senderId, receiverId, subject, messageText);
            TempData["Success"] = "Message sent!";
            return RedirectToAction("Messages");
        }

        [HttpGet]
        public IActionResult Notifications()
        {
            if (!IsLoggedIn()) return RedirectToAction("Login", "Account");
            LoadLayoutData("Notifications");
            return View();
        }
    }
}