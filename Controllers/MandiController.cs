using System;
using System.Data;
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

        private void LoadHeaderData()
        {
            ViewBag.UserId = HttpContext.Session.GetInt32("UserId") ?? 0;
            ViewBag.UserName = HttpContext.Session.GetString("UserName") ?? "";
            ViewBag.UserRole = HttpContext.Session.GetString("UserRole") ?? "";
            ViewBag.Notifications = _db.GetNotifications();
        }

        // 1. CUSTOMER DASHBOARD (Vegetable Grid with Images + Order Menu)
        [HttpGet]
        public IActionResult CustomerDashboard(int nodeId = 1, int categoryId = 0)
        {
            if (!IsLoggedIn()) return RedirectToAction("Login", "Account");
            LoadHeaderData();

            ViewBag.NodeId = nodeId;
            ViewBag.CategoryId = categoryId;
            ViewBag.Produce = _db.GetProduceAtNode(nodeId, categoryId);
            return View();
        }

        // Place Order -> Redirects to Separate Receipt Page
        [HttpPost]
        public IActionResult PlaceOrder(int nodeId, int produceId, decimal qtyKg, string paymentMethod)
        {
            if (!IsLoggedIn()) return RedirectToAction("Login", "Account");
            int customerId = HttpContext.Session.GetInt32("UserId") ?? 0;

            try
            {
                IPayment payment = paymentMethod == "MobileWallet" ? new WalletPayment() : new CardPayment();

                DataTable items = _db.GetProduceAtNode(nodeId);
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
                    return RedirectToAction("CustomerDashboard", new { nodeId });
                }

                var (orderId, _) = _db.PlaceOrder(customerId, nodeId, produceId, qtyKg, payment.PaymentType);
                return RedirectToAction("Receipt", new { orderId });
            }
            catch (Exception ex)
            {
                TempData["Error"] = ex.Message;
                return RedirectToAction("CustomerDashboard", new { nodeId });
            }
        }

        // 2. SEPARATE RECEIPT PAGE
        [HttpGet]
        public IActionResult Receipt(int orderId)
        {
            if (!IsLoggedIn()) return RedirectToAction("Login", "Account");
            LoadHeaderData();

            DataRow? receipt = _db.GetReceiptDetails(orderId);
            if (receipt == null) return RedirectToAction("MyOrders");

            ViewBag.Receipt = receipt;
            return View();
        }

        // 3. SEPARATE CUSTOMER ORDERS HISTORY PAGE
        [HttpGet]
        public IActionResult MyOrders()
        {
            if (!IsLoggedIn()) return RedirectToAction("Login", "Account");
            LoadHeaderData();

            int customerId = HttpContext.Session.GetInt32("UserId") ?? 0;
            ViewBag.Orders = _db.GetCustomerOrders(customerId);
            return View();
        }

        // 4. ZAMEENDAR DASHBOARD
        [HttpGet]
        public IActionResult ZameendarDashboard()
        {
            if (!IsLoggedIn()) return RedirectToAction("Login", "Account");
            LoadHeaderData();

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
                TempData["Success"] = "Produce batch sent to City Node (supplier identity hidden from customers).";
            }
            catch (Exception ex)
            {
                TempData["Error"] = ex.Message;
            }
            return RedirectToAction("ZameendarDashboard");
        }

        // 5. NODE MANAGER DASHBOARD
        [HttpGet]
        public IActionResult NodeManagerDashboard()
        {
            if (!IsLoggedIn()) return RedirectToAction("Login", "Account");
            LoadHeaderData();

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
            return RedirectToAction("NodeManagerDashboard");
        }

        [HttpPost]
        public IActionResult ApproveBatch(int batchId)
        {
            if (!IsLoggedIn()) return RedirectToAction("Login", "Account");
            try
            {
                _db.ApproveBatch(batchId);
                TempData["Success"] = $"Batch #{batchId} approved and added to node inventory.";
            }
            catch (Exception ex)
            {
                TempData["Error"] = ex.Message;
            }
            return RedirectToAction("NodeManagerDashboard");
        }

        // 6. ADMIN DASHBOARD (KPIs & Node Sales)
        [HttpGet]
        public IActionResult AdminDashboard()
        {
            if (!IsLoggedIn()) return RedirectToAction("Login", "Account");
            LoadHeaderData();

            ViewBag.ProfitKpi = _db.GetProfitKpi();
            ViewBag.NodeSales = _db.GetNodeSalesKpi();
            return View();
        }

        // 7. TEXT QUERY MENU BETWEEN USERS & ADMIN
        [HttpGet]
        public IActionResult Messages()
        {
            if (!IsLoggedIn()) return RedirectToAction("Login", "Account");
            LoadHeaderData();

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
    }
}