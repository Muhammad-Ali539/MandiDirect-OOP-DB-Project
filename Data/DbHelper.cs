using System;
using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using MandiDirect.Models;

namespace MandiDirect.Data
{
    public class DbHelper
    {
        private readonly string _connString;

        public DbHelper(IConfiguration config)
        {
            _connString = config.GetConnectionString("DefaultConnection")
                ?? throw new Exception("DefaultConnection missing in appsettings.json.");
        }

        private SqlConnection OpenConn()
        {
            SqlConnection conn = new SqlConnection(_connString);
            conn.Open();
            return conn;
        }

        public void RegisterUser(string fullName, string email, string password, string phone, string role, string question, string answer, string cityArea)
        {
            using SqlConnection conn = OpenConn();
            using SqlCommand cmd = new SqlCommand("sp_RegisterUser", conn);
            cmd.CommandType = CommandType.StoredProcedure;

            cmd.Parameters.AddWithValue("@FullName", fullName.Trim());
            cmd.Parameters.AddWithValue("@Email", email.Trim());
            cmd.Parameters.AddWithValue("@Password", password);
            cmd.Parameters.AddWithValue("@Phone", phone.Trim());
            cmd.Parameters.AddWithValue("@Role", role);
            cmd.Parameters.AddWithValue("@SecurityQuestion", question);
            cmd.Parameters.AddWithValue("@SecurityAnswer", answer.Trim());
            cmd.Parameters.AddWithValue("@CityArea", cityArea.Trim());

            cmd.ExecuteNonQuery();
        }

        public User? Login(string email, string password)
        {
            using SqlConnection conn = OpenConn();
            string sql = @"SELECT UserID, FullName, Email, Phone, Role, CityArea
                           FROM Users WHERE Email = @Email AND Password = @Password;";

            using SqlCommand cmd = new SqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@Email", email.Trim());
            cmd.Parameters.AddWithValue("@Password", password);

            using SqlDataReader r = cmd.ExecuteReader();
            if (!r.Read()) return null;

            string role = r["Role"].ToString() ?? "";
            User u = role switch
            {
                "Admin" => new Admin(),
                "Zameendar" => new Zameendar(),
                "NodeManager" => new NodeManager(),
                _ => new Customer()
            };

            u.UserId = Convert.ToInt32(r["UserID"]);
            u.FullName = r["FullName"].ToString() ?? "";
            u.Email = r["Email"].ToString() ?? "";
            u.Phone = r["Phone"].ToString() ?? "";
            u.Role = role;
            u.CityArea = r["CityArea"].ToString() ?? "Lahore - Model Town";
            return u;
        }

        public void UpdateProfile(int userId, string fullName, string phone, string cityArea)
        {
            using SqlConnection conn = OpenConn();
            string sql = @"UPDATE Users
                           SET FullName = @FullName, Phone = @Phone, CityArea = @CityArea
                           WHERE UserID = @UserID;";
            using SqlCommand cmd = new SqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@UserID", userId);
            cmd.Parameters.AddWithValue("@FullName", fullName.Trim());
            cmd.Parameters.AddWithValue("@Phone", phone.Trim());
            cmd.Parameters.AddWithValue("@CityArea", cityArea.Trim());
            cmd.ExecuteNonQuery();
        }

        public string? GetSecurityQuestion(string email)
        {
            using SqlConnection conn = OpenConn();
            string sql = "SELECT SecurityQuestion FROM Users WHERE Email = @Email;";
            using SqlCommand cmd = new SqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@Email", email.Trim());
            return cmd.ExecuteScalar()?.ToString();
        }

        public bool ResetPassword(string email, string answer, string newPassword)
        {
            using SqlConnection conn = OpenConn();
            string sql = @"UPDATE Users SET Password = @NewPassword
                           WHERE Email = @Email AND LOWER(SecurityAnswer) = LOWER(@Answer);";
            using SqlCommand cmd = new SqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@Email", email.Trim());
            cmd.Parameters.AddWithValue("@Answer", answer.Trim());
            cmd.Parameters.AddWithValue("@NewPassword", newPassword);
            return cmd.ExecuteNonQuery() > 0;
        }

        public DataTable SearchProduce(int nodeId, int categoryId)
        {
            using SqlConnection conn = OpenConn();
            string sql = @"SELECT p.ProduceID, p.ProduceName, p.ImageUrl, c.CategoryName,
                                  pp.RetailPricePerKg, ni.AvailableKg
                           FROM NodeInventory ni
                           JOIN Produce p ON ni.ProduceID = p.ProduceID
                           JOIN Categories c ON p.CategoryID = c.CategoryID
                           JOIN ProducePrices pp ON p.ProduceID = pp.ProduceID AND pp.IsCurrent = 1
                           WHERE ni.NodeID = @NodeID AND ni.AvailableKg > 0";

            if (categoryId > 0) sql += " AND p.CategoryID = @CategoryID";

            using SqlCommand cmd = new SqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@NodeID", nodeId);
            if (categoryId > 0) cmd.Parameters.AddWithValue("@CategoryID", categoryId);

            using SqlDataAdapter da = new SqlDataAdapter(cmd);
            DataTable dt = new DataTable();
            da.Fill(dt);
            return dt;
        }

        public DataTable SearchProduce(int nodeId, string keyword)
        {
            using SqlConnection conn = OpenConn();
            string sql = @"SELECT p.ProduceID, p.ProduceName, p.ImageUrl, c.CategoryName,
                                  pp.RetailPricePerKg, ni.AvailableKg
                           FROM NodeInventory ni
                           JOIN Produce p ON ni.ProduceID = p.ProduceID
                           JOIN Categories c ON p.CategoryID = c.CategoryID
                           JOIN ProducePrices pp ON p.ProduceID = pp.ProduceID AND pp.IsCurrent = 1
                           WHERE ni.NodeID = @NodeID AND ni.AvailableKg > 0
                             AND (p.ProduceName LIKE @Kw OR c.CategoryName LIKE @Kw);";

            using SqlCommand cmd = new SqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@NodeID", nodeId);
            cmd.Parameters.AddWithValue("@Kw", "%" + keyword.Trim() + "%");

            using SqlDataAdapter da = new SqlDataAdapter(cmd);
            DataTable dt = new DataTable();
            da.Fill(dt);
            return dt;
        }

        public (int OrderId, string ReceiptCode) PlaceOrder(int customerId, int nodeId, int produceId, decimal qtyKg, string paymentMethod)
        {
            using SqlConnection conn = OpenConn();
            using SqlCommand cmd = new SqlCommand("sp_PlaceOrder", conn);
            cmd.CommandType = CommandType.StoredProcedure;

            cmd.Parameters.AddWithValue("@CustomerID", customerId);
            cmd.Parameters.AddWithValue("@NodeID", nodeId);
            cmd.Parameters.AddWithValue("@ProduceID", produceId);
            cmd.Parameters.AddWithValue("@QuantityKg", qtyKg);
            cmd.Parameters.AddWithValue("@PaymentMethod", paymentMethod);

            SqlParameter orderIdParam = new SqlParameter("@NewOrderID", SqlDbType.Int) { Direction = ParameterDirection.Output };
            SqlParameter codeParam = new SqlParameter("@GeneratedCode", SqlDbType.NVarChar, 10) { Direction = ParameterDirection.Output };
            cmd.Parameters.Add(orderIdParam);
            cmd.Parameters.Add(codeParam);

            cmd.ExecuteNonQuery();
            return (Convert.ToInt32(orderIdParam.Value), codeParam.Value?.ToString() ?? "");
        }

        public DataRow? GetReceiptDetails(int orderId)
        {
            using SqlConnection conn = OpenConn();
            string sql = @"SELECT o.OrderID, o.OrderDate, o.TotalAmount,
                                  u.FullName AS CustomerName,
                                  cn.CityName, cn.AreaName,
                                  p.ProduceName, oi.QuantityKg, oi.UnitPrice,
                                  pay.PaymentMethod,
                                  d.ReceiptCode, d.PickupStatus
                           FROM Orders o
                           JOIN Users u ON o.CustomerID = u.UserID
                           JOIN CityNodes cn ON o.NodeID = cn.NodeID
                           JOIN OrderItems oi ON o.OrderID = oi.OrderID
                           JOIN Produce p ON oi.ProduceID = p.ProduceID
                           JOIN Payments pay ON o.OrderID = pay.OrderID
                           JOIN Deliveries d ON o.OrderID = d.OrderID
                           WHERE o.OrderID = @OrderID;";

            using SqlCommand cmd = new SqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@OrderID", orderId);
            using SqlDataAdapter da = new SqlDataAdapter(cmd);
            DataTable dt = new DataTable();
            da.Fill(dt);
            return dt.Rows.Count > 0 ? dt.Rows[0] : null;
        }

        public DataTable GetCustomerOrders(int customerId)
        {
            using SqlConnection conn = OpenConn();
            string sql = @"SELECT o.OrderID, o.OrderDate, o.TotalAmount, cn.AreaName,
                                  p.ProduceName, oi.QuantityKg, d.ReceiptCode, d.PickupStatus
                           FROM Orders o
                           JOIN CityNodes cn ON o.NodeID = cn.NodeID
                           JOIN OrderItems oi ON o.OrderID = oi.OrderID
                           JOIN Produce p ON oi.ProduceID = p.ProduceID
                           JOIN Deliveries d ON o.OrderID = d.OrderID
                           WHERE o.CustomerID = @CustomerID
                           ORDER BY o.OrderDate DESC;";

            using SqlCommand cmd = new SqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@CustomerID", customerId);
            using SqlDataAdapter da = new SqlDataAdapter(cmd);
            DataTable dt = new DataTable();
            da.Fill(dt);
            return dt;
        }

        public void AddSupplyBatch(int zameendarId, int nodeId, int produceId, decimal suppliedKg, DateTime harvestDate, DateTime expiryDate)
        {
            using SqlConnection conn = OpenConn();
            string sql = @"INSERT INTO SupplyBatches (ZameendarID, NodeID, ProduceID, SuppliedKg, HarvestDate, ExpiryDate, Status)
                           VALUES (@ZameendarID, @NodeID, @ProduceID, @SuppliedKg, @HarvestDate, @ExpiryDate, 'Pending');";
            using SqlCommand cmd = new SqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@ZameendarID", zameendarId);
            cmd.Parameters.AddWithValue("@NodeID", nodeId);
            cmd.Parameters.AddWithValue("@ProduceID", produceId);
            cmd.Parameters.AddWithValue("@SuppliedKg", suppliedKg);
            cmd.Parameters.AddWithValue("@HarvestDate", harvestDate.Date);
            cmd.Parameters.AddWithValue("@ExpiryDate", expiryDate.Date);
            cmd.ExecuteNonQuery();
        }

        public DataTable GetSupplyBatches()
        {
            using SqlConnection conn = OpenConn();
            string sql = @"SELECT sb.BatchID, u.FullName AS FarmerName, cn.AreaName,
                                  p.ProduceName, sb.SuppliedKg, sb.HarvestDate, sb.ExpiryDate, sb.Status
                           FROM SupplyBatches sb
                           JOIN Users u ON sb.ZameendarID = u.UserID
                           JOIN CityNodes cn ON sb.NodeID = cn.NodeID
                           JOIN Produce p ON sb.ProduceID = p.ProduceID
                           ORDER BY sb.BatchID DESC;";
            using SqlDataAdapter da = new SqlDataAdapter(sql, conn);
            DataTable dt = new DataTable();
            da.Fill(dt);
            return dt;
        }

        public void ApproveBatch(int batchId)
        {
            using SqlConnection conn = OpenConn();
            using SqlCommand cmd = new SqlCommand("sp_ApproveBatch", conn);
            cmd.CommandType = CommandType.StoredProcedure;
            cmd.Parameters.AddWithValue("@BatchID", batchId);
            cmd.ExecuteNonQuery();
        }

        public void VerifyReceipt(string receiptCode, int nodeId)
        {
            using SqlConnection conn = OpenConn();
            using SqlCommand cmd = new SqlCommand("sp_VerifyReceipt", conn);
            cmd.CommandType = CommandType.StoredProcedure;
            cmd.Parameters.AddWithValue("@ReceiptCode", receiptCode.Trim().ToUpper());
            cmd.Parameters.AddWithValue("@NodeID", nodeId);
            cmd.ExecuteNonQuery();
        }

        public DataTable GetNotifications()
        {
            using SqlConnection conn = OpenConn();
            string sql = "SELECT AlertID, Message, CreatedAt FROM InventoryAlerts ORDER BY AlertID DESC;";
            using SqlDataAdapter da = new SqlDataAdapter(sql, conn);
            DataTable dt = new DataTable();
            da.Fill(dt);
            return dt;
        }

        public DataTable GetUserMessages(int userId, string role)
        {
            using SqlConnection conn = OpenConn();
            string sql = role == "Admin"
                ? @"SELECT m.MessageID, s.FullName AS SenderName, s.UserID AS SenderID, r.FullName AS ReceiverName,
                           m.Subject, m.MessageText, m.SentAt
                    FROM SupportMessages m
                    JOIN Users s ON m.SenderID = s.UserID
                    JOIN Users r ON m.ReceiverID = r.UserID
                    ORDER BY m.SentAt DESC;"
                : @"SELECT m.MessageID, s.FullName AS SenderName, s.UserID AS SenderID, r.FullName AS ReceiverName,
                           m.Subject, m.MessageText, m.SentAt
                    FROM SupportMessages m
                    JOIN Users s ON m.SenderID = s.UserID
                    JOIN Users r ON m.ReceiverID = r.UserID
                    WHERE m.SenderID = @UserID OR m.ReceiverID = @UserID
                    ORDER BY m.SentAt DESC;";

            using SqlCommand cmd = new SqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@UserID", userId);
            using SqlDataAdapter da = new SqlDataAdapter(cmd);
            DataTable dt = new DataTable();
            da.Fill(dt);
            return dt;
        }

        public void SendMessage(int senderId, int receiverId, string subject, string messageText)
        {
            using SqlConnection conn = OpenConn();
            string sql = @"INSERT INTO SupportMessages (SenderID, ReceiverID, Subject, MessageText)
                           VALUES (@SenderID, @ReceiverID, @Subject, @MessageText);";
            using SqlCommand cmd = new SqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@SenderID", senderId);
            cmd.Parameters.AddWithValue("@ReceiverID", receiverId);
            cmd.Parameters.AddWithValue("@Subject", subject.Trim());
            cmd.Parameters.AddWithValue("@MessageText", messageText.Trim());
            cmd.ExecuteNonQuery();
        }

        public (decimal Revenue, decimal FarmCost, decimal NetProfit) GetProfitKpi()
        {
            using SqlConnection conn = OpenConn();
            string sql = "SELECT TotalRevenue, TotalFarmCost, NetProfit FROM vw_KPI_Profit;";
            using SqlCommand cmd = new SqlCommand(sql, conn);
            using SqlDataReader r = cmd.ExecuteReader();
            if (!r.Read()) return (0m, 0m, 0m);
            return (Convert.ToDecimal(r["TotalRevenue"]), Convert.ToDecimal(r["TotalFarmCost"]), Convert.ToDecimal(r["NetProfit"]));
        }

        public DataTable GetNodeSalesKpi()
        {
            using SqlConnection conn = OpenConn();
            string sql = "SELECT NodeID, CityName, AreaName, TotalOrders, TotalSales FROM vw_KPI_NodeSales;";
            using SqlDataAdapter da = new SqlDataAdapter(sql, conn);
            DataTable dt = new DataTable();
            da.Fill(dt);
            return dt;
        }
    }
}