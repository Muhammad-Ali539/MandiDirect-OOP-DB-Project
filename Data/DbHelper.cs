using System;
using System.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using MandiDirect.Models;

namespace MandiDirect.Data
{
    public class DbHelper
    {
        private readonly string _connString;
        private readonly IPasswordHasher<User> _passwordHasher;

        public DbHelper(IConfiguration config, IPasswordHasher<User> passwordHasher)
        {
            _connString = config.GetConnectionString("DefaultConnection")
                ?? throw new Exception("DefaultConnection missing in appsettings.json.");
            _passwordHasher = passwordHasher;
        }

        private SqlConnection OpenConn()
        {
            SqlConnection conn = new SqlConnection(_connString);
            conn.Open();
            return conn;
        }

        public void RegisterUser(string fullName, string email, string password, string phone, string role,
            string question, string answer, string cityArea)
        {
            using SqlConnection conn = OpenConn();
            using SqlCommand cmd = new SqlCommand("sp_RegisterUser", conn);
            cmd.CommandType = CommandType.StoredProcedure;

            string passwordHash = _passwordHasher.HashPassword(new User(), password);
            cmd.Parameters.AddWithValue("@FullName", fullName.Trim());
            cmd.Parameters.AddWithValue("@Email", email.Trim().ToLowerInvariant());
            cmd.Parameters.AddWithValue("@Password", passwordHash);
            cmd.Parameters.AddWithValue("@Phone", phone.Trim());
            cmd.Parameters.AddWithValue("@Role", role);
            cmd.Parameters.AddWithValue("@SecurityQuestion", question);
            cmd.Parameters.AddWithValue("@SecurityAnswer", answer.Trim());
            cmd.Parameters.AddWithValue("@CityArea", cityArea.Trim());

            cmd.ExecuteNonQuery();
        }

        public bool EmailExists(string email)
        {
            using SqlConnection conn = OpenConn();
            using SqlCommand cmd = new SqlCommand(
                "SELECT COUNT(*) FROM Users WHERE LOWER(Email) = LOWER(@Email);", conn);
            cmd.Parameters.AddWithValue("@Email", email.Trim());
            return Convert.ToInt32(cmd.ExecuteScalar()) > 0;
        }

        public bool IsValidCityArea(string cityArea)
        {
            using SqlConnection conn = OpenConn();
            using SqlCommand cmd = new SqlCommand(
                "SELECT COUNT(*) FROM CityNodes WHERE CityName + ' - ' + AreaName = @CityArea;", conn);
            cmd.Parameters.AddWithValue("@CityArea", cityArea.Trim());
            return Convert.ToInt32(cmd.ExecuteScalar()) > 0;
        }

        public User? Login(string email, string password)
        {
            using SqlConnection conn = OpenConn();
            string sql = @"SELECT UserID, FullName, Email, Phone, Role, CityArea, Password
                           FROM Users WHERE Email = @Email;";

            using SqlCommand cmd = new SqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@Email", email.Trim());

            User user;
            string storedPassword;
            using (SqlDataReader r = cmd.ExecuteReader())
            {
                if (!r.Read()) return null;

                string role = r["Role"].ToString() ?? "";
                user = role switch
                {
                    "Admin" => new Admin(),
                    "Zameendar" => new Zameendar(),
                    "NodeManager" => new NodeManager(),
                    _ => new Customer()
                };

                user.UserId = Convert.ToInt32(r["UserID"]);
                user.FullName = r["FullName"].ToString() ?? "";
                user.Email = r["Email"].ToString() ?? "";
                user.Phone = r["Phone"].ToString() ?? "";
                user.Role = role;
                user.CityArea = r["CityArea"].ToString() ?? "Lahore - Model Town";
                storedPassword = r["Password"].ToString() ?? "";
            }

            PasswordVerificationResult verification =
                _passwordHasher.VerifyHashedPassword(user, storedPassword, password);
            bool legacyPasswordMatch = verification == PasswordVerificationResult.Failed
                && string.Equals(storedPassword, password, StringComparison.Ordinal);
            if (verification == PasswordVerificationResult.Failed && !legacyPasswordMatch)
                return null;

            if (legacyPasswordMatch || verification == PasswordVerificationResult.SuccessRehashNeeded)
            {
                string upgradedHash = _passwordHasher.HashPassword(user, password);
                using SqlCommand update = new SqlCommand(
                    "UPDATE Users SET Password = @Password WHERE UserID = @UserID;", conn);
                update.Parameters.AddWithValue("@Password", upgradedHash);
                update.Parameters.AddWithValue("@UserID", user.UserId);
                update.ExecuteNonQuery();
            }

            return user;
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

        public int CreatePasswordResetCode(string email, string codeHash, string codeSalt)
        {
            using SqlConnection conn = OpenConn();
            using SqlCommand cmd = new SqlCommand("sp_CreatePasswordResetCode", conn);
            cmd.CommandType = CommandType.StoredProcedure;
            cmd.Parameters.AddWithValue("@Email", email.Trim());
            cmd.Parameters.AddWithValue("@CodeHash", codeHash);
            cmd.Parameters.AddWithValue("@CodeSalt", codeSalt);

            SqlParameter result = new SqlParameter("@Result", SqlDbType.Int);
            result.Direction = ParameterDirection.Output;
            cmd.Parameters.Add(result);

            cmd.ExecuteNonQuery();
            return Convert.ToInt32(result.Value);
        }

        public int VerifyAndResetPassword(string email, string code, string passwordHash)
        {
            using SqlConnection conn = OpenConn();
            using SqlCommand cmd = new SqlCommand("sp_VerifyPasswordReset", conn);
            cmd.CommandType = CommandType.StoredProcedure;
            cmd.Parameters.AddWithValue("@Email", email.Trim());
            cmd.Parameters.AddWithValue("@Code", code);
            cmd.Parameters.AddWithValue("@NewPasswordHash", passwordHash);

            SqlParameter result = new SqlParameter("@Result", SqlDbType.Int);
            result.Direction = ParameterDirection.Output;
            cmd.Parameters.Add(result);

            cmd.ExecuteNonQuery();
            return Convert.ToInt32(result.Value);
        }

        public DataTable SearchProduce(int nodeId, int categoryId)
        {
            using SqlConnection conn = OpenConn();
            string sql = @"SELECT p.ProduceID, p.ProduceName, p.ImageUrl, p.Description, c.CategoryName,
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
            string sql = @"SELECT p.ProduceID, p.ProduceName, p.ImageUrl, p.Description, c.CategoryName,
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

        public DataTable GetCategories()
        {
            using SqlConnection conn = OpenConn();
            using SqlDataAdapter da = new SqlDataAdapter(
                "SELECT CategoryID, CategoryName FROM Categories ORDER BY CategoryName;", conn);
            DataTable dt = new DataTable();
            da.Fill(dt);
            return dt;
        }

        public DataTable GetProduceItems()
        {
            using SqlConnection conn = OpenConn();
            string sql = "SELECT ProduceID, ProduceName FROM Produce ORDER BY ProduceName;";
            using SqlDataAdapter da = new SqlDataAdapter(sql, conn);
            DataTable dt = new DataTable();
            da.Fill(dt);
            return dt;
        }

        public DataTable GetCityNodes()
        {
            using SqlConnection conn = OpenConn();
            string sql = @"SELECT NodeID, CityName, AreaName,
                                  CONVERT(VARCHAR(5), OpenTime, 108) AS OpenTime,
                                  CONVERT(VARCHAR(5), CloseTime, 108) AS CloseTime,
                                  DaysOpen
                           FROM CityNodes ORDER BY NodeID;";
            using SqlDataAdapter da = new SqlDataAdapter(sql, conn);
            DataTable dt = new DataTable();
            da.Fill(dt);
            return dt;
        }

        public int GetPendingProductRequestCount(int farmerId)
        {
            using SqlConnection conn = OpenConn();
            using SqlCommand cmd = new SqlCommand(
                "SELECT COUNT(*) FROM ProductRequests WHERE FarmerID = @FarmerID AND Status = 'Pending';", conn);
            cmd.Parameters.AddWithValue("@FarmerID", farmerId);
            return Convert.ToInt32(cmd.ExecuteScalar());
        }

        public int GetPendingAdminProductRequestCount()
        {
            using SqlConnection conn = OpenConn();
            using SqlCommand cmd = new SqlCommand(
                "SELECT COUNT(*) FROM ProductRequests WHERE Status = 'Pending';", conn);
            return Convert.ToInt32(cmd.ExecuteScalar());
        }

        public DataTable GetProductRequests(int farmerId, bool isAdmin)
        {
            using SqlConnection conn = OpenConn();
            string farmerFilter = isAdmin ? "" : "WHERE pr.FarmerID = @FarmerID";
            string sql = $@"SELECT pr.RequestID, pr.ProduceName, c.CategoryName, pr.ImageUrl,
                                  pr.Description, pr.FarmPricePerKg, pr.RetailPricePerKg,
                                  pr.Status, pr.AdminNote, pr.CreatedAt, u.FullName AS FarmerName
                           FROM ProductRequests pr
                           JOIN Categories c ON pr.CategoryID = c.CategoryID
                           JOIN Users u ON pr.FarmerID = u.UserID
                           {farmerFilter}
                           ORDER BY CASE WHEN pr.Status = 'Pending' THEN 0 ELSE 1 END, pr.CreatedAt DESC;";
            using SqlCommand cmd = new SqlCommand(sql, conn);
            if (!isAdmin)
                cmd.Parameters.AddWithValue("@FarmerID", farmerId);
            using SqlDataAdapter da = new SqlDataAdapter(cmd);
            DataTable dt = new DataTable();
            da.Fill(dt);
            return dt;
        }

        public void SubmitProductRequest(int farmerId, string produceName, int categoryId, string imageUrl,
            string description, decimal farmPricePerKg, decimal retailPricePerKg)
        {
            using SqlConnection conn = OpenConn();
            using SqlTransaction transaction = conn.BeginTransaction();
            try
            {
                using SqlCommand countCmd = new SqlCommand(
                    "SELECT COUNT(*) FROM ProductRequests WITH (UPDLOCK, HOLDLOCK) WHERE FarmerID = @FarmerID AND Status = 'Pending';",
                    conn, transaction);
                countCmd.Parameters.AddWithValue("@FarmerID", farmerId);
                if (Convert.ToInt32(countCmd.ExecuteScalar()) >= 5)
                    throw new InvalidOperationException("You can have up to 5 pending produce requests at a time.");

                string sql = @"INSERT INTO ProductRequests
                                   (FarmerID, ProduceName, CategoryID, ImageUrl, Description, FarmPricePerKg, RetailPricePerKg)
                               VALUES
                                   (@FarmerID, @ProduceName, @CategoryID, @ImageUrl, @Description, @FarmPricePerKg, @RetailPricePerKg);";
                using SqlCommand cmd = new SqlCommand(sql, conn, transaction);
                cmd.Parameters.AddWithValue("@FarmerID", farmerId);
                cmd.Parameters.AddWithValue("@ProduceName", produceName.Trim());
                cmd.Parameters.AddWithValue("@CategoryID", categoryId);
                cmd.Parameters.AddWithValue("@ImageUrl", imageUrl.Trim());
                cmd.Parameters.AddWithValue("@Description", description.Trim());
                cmd.Parameters.AddWithValue("@FarmPricePerKg", farmPricePerKg);
                cmd.Parameters.AddWithValue("@RetailPricePerKg", retailPricePerKg);
                cmd.ExecuteNonQuery();
                transaction.Commit();
            }
            catch
            {
                transaction.Rollback();
                throw;
            }
        }

        public void ReviewProductRequest(int requestId, int adminId, bool approve, string adminNote)
        {
            using SqlConnection conn = OpenConn();
            using SqlTransaction transaction = conn.BeginTransaction();
            try
            {
                string requestSql = @"SELECT ProduceName, CategoryID, ImageUrl, Description,
                                             FarmPricePerKg, RetailPricePerKg
                                      FROM ProductRequests WITH (UPDLOCK, HOLDLOCK)
                                      WHERE RequestID = @RequestID AND Status = 'Pending';";
                string produceName;
                int categoryId;
                string imageUrl;
                string description;
                decimal farmPrice;
                decimal retailPrice;
                using (SqlCommand requestCmd = new SqlCommand(requestSql, conn, transaction))
                {
                    requestCmd.Parameters.AddWithValue("@RequestID", requestId);
                    using SqlDataReader reader = requestCmd.ExecuteReader();
                    if (!reader.Read())
                        throw new InvalidOperationException("Pending produce request was not found.");
                    produceName = reader["ProduceName"].ToString() ?? "";
                    categoryId = Convert.ToInt32(reader["CategoryID"]);
                    imageUrl = reader["ImageUrl"].ToString() ?? "";
                    description = reader["Description"].ToString() ?? "";
                    farmPrice = Convert.ToDecimal(reader["FarmPricePerKg"]);
                    retailPrice = Convert.ToDecimal(reader["RetailPricePerKg"]);
                }

                if (approve)
                {
                    using SqlCommand duplicateCmd = new SqlCommand(
                        "SELECT COUNT(*) FROM Produce WHERE LOWER(ProduceName) = LOWER(@ProduceName);", conn, transaction);
                    duplicateCmd.Parameters.AddWithValue("@ProduceName", produceName);
                    if (Convert.ToInt32(duplicateCmd.ExecuteScalar()) > 0)
                        throw new InvalidOperationException("A produce item with this name already exists.");

                    string insertProduceSql = @"INSERT INTO Produce (CategoryID, ProduceName, Unit, ImageUrl, Description)
                                                VALUES (@CategoryID, @ProduceName, 'Kg', @ImageUrl, @Description);
                                                SELECT CAST(SCOPE_IDENTITY() AS INT);";
                    int produceId;
                    using (SqlCommand insertProduce = new SqlCommand(insertProduceSql, conn, transaction))
                    {
                        insertProduce.Parameters.AddWithValue("@CategoryID", categoryId);
                        insertProduce.Parameters.AddWithValue("@ProduceName", produceName);
                        insertProduce.Parameters.AddWithValue("@ImageUrl", imageUrl);
                        insertProduce.Parameters.AddWithValue("@Description", description);
                        produceId = Convert.ToInt32(insertProduce.ExecuteScalar());
                    }

                    using (SqlCommand priceCmd = new SqlCommand(
                        @"INSERT INTO ProducePrices (ProduceID, FarmPricePerKg, RetailPricePerKg, IsCurrent)
                          VALUES (@ProduceID, @FarmPrice, @RetailPrice, 1);
                          INSERT INTO NodeInventory (NodeID, ProduceID, AvailableKg)
                          SELECT NodeID, @ProduceID, 0 FROM CityNodes;", conn, transaction))
                    {
                        priceCmd.Parameters.AddWithValue("@ProduceID", produceId);
                        priceCmd.Parameters.AddWithValue("@FarmPrice", farmPrice);
                        priceCmd.Parameters.AddWithValue("@RetailPrice", retailPrice);
                        priceCmd.ExecuteNonQuery();
                    }
                }

                using SqlCommand reviewCmd = new SqlCommand(
                    @"UPDATE ProductRequests
                      SET Status = @Status, AdminNote = @AdminNote,
                          ReviewedBy = @AdminID, ReviewedAt = GETDATE()
                      WHERE RequestID = @RequestID AND Status = 'Pending';", conn, transaction);
                reviewCmd.Parameters.AddWithValue("@Status", approve ? "Approved" : "Rejected");
                reviewCmd.Parameters.AddWithValue("@AdminNote", adminNote.Trim());
                reviewCmd.Parameters.AddWithValue("@AdminID", adminId);
                reviewCmd.Parameters.AddWithValue("@RequestID", requestId);
                if (reviewCmd.ExecuteNonQuery() != 1)
                    throw new InvalidOperationException("The request has already been reviewed.");

                transaction.Commit();
            }
            catch
            {
                transaction.Rollback();
                throw;
            }
        }

        public DataTable GetAnnouncements(string role)
        {
            using SqlConnection conn = OpenConn();
            string sql = @"SELECT a.AnnouncementID, a.Title, a.MessageText, a.Audience, a.CreatedAt,
                                  u.FullName AS AdminName
                           FROM Announcements a
                           JOIN Users u ON a.CreatedBy = u.UserID
                           WHERE a.IsActive = 1
                             AND (@Role = 'Admin'
                                  OR a.Audience = 'Everyone'
                                  OR (@Role = 'Zameendar' AND a.Audience = 'Farmers')
                                  OR (@Role = 'Customer' AND a.Audience = 'Customers'))
                           ORDER BY a.CreatedAt DESC;";
            using SqlCommand cmd = new SqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@Role", role);
            using SqlDataAdapter da = new SqlDataAdapter(cmd);
            DataTable dt = new DataTable();
            da.Fill(dt);
            return dt;
        }

        public int GetUnreadAnnouncementCount(int userId, string role)
        {
            if (role == "Admin")
                return 0;

            using SqlConnection conn = OpenConn();
            string sql = @"SELECT COUNT(*)
                           FROM Announcements a
                           WHERE a.IsActive = 1
                             AND (a.Audience = 'Everyone'
                                  OR (@Role = 'Zameendar' AND a.Audience = 'Farmers')
                                  OR (@Role = 'Customer' AND a.Audience = 'Customers'))
                             AND NOT EXISTS (
                                 SELECT 1
                                 FROM AnnouncementReads ar
                                 WHERE ar.UserID = @UserID
                                   AND ar.AnnouncementID = a.AnnouncementID
                             );";
            using SqlCommand cmd = new SqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@UserID", userId);
            cmd.Parameters.AddWithValue("@Role", role);
            return Convert.ToInt32(cmd.ExecuteScalar());
        }

        public void MarkAnnouncementsRead(int userId, string role)
        {
            if (role == "Admin")
                return;

            using SqlConnection conn = OpenConn();
            string sql = @"INSERT INTO AnnouncementReads (UserID, AnnouncementID)
                           SELECT @UserID, a.AnnouncementID
                           FROM Announcements a
                           WHERE a.IsActive = 1
                             AND (a.Audience = 'Everyone'
                                  OR (@Role = 'Zameendar' AND a.Audience = 'Farmers')
                                  OR (@Role = 'Customer' AND a.Audience = 'Customers'))
                             AND NOT EXISTS (
                                 SELECT 1
                                 FROM AnnouncementReads ar WITH (UPDLOCK, HOLDLOCK)
                                 WHERE ar.UserID = @UserID
                                   AND ar.AnnouncementID = a.AnnouncementID
                             );";
            using SqlCommand cmd = new SqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@UserID", userId);
            cmd.Parameters.AddWithValue("@Role", role);
            cmd.ExecuteNonQuery();
        }

        public void CreateAnnouncement(int adminId, string title, string messageText, string audience)
        {
            using SqlConnection conn = OpenConn();
            using SqlCommand cmd = new SqlCommand(
                "INSERT INTO Announcements (Title, MessageText, Audience, CreatedBy) VALUES (@Title, @MessageText, @Audience, @CreatedBy);", conn);
            cmd.Parameters.AddWithValue("@Title", title.Trim());
            cmd.Parameters.AddWithValue("@MessageText", messageText.Trim());
            cmd.Parameters.AddWithValue("@Audience", audience);
            cmd.Parameters.AddWithValue("@CreatedBy", adminId);
            cmd.ExecuteNonQuery();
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

        public DataRow? GetReceiptDetails(int orderId, int customerId)
        {
            using SqlConnection conn = OpenConn();
            string sql = @"SELECT o.OrderID, o.OrderDate, o.TotalAmount,
                                  u.FullName AS CustomerName,
                                  cn.CityName, cn.AreaName,
                                  p.ProduceName, oi.QuantityKg, oi.UnitPrice,
                                  pay.PaymentMethod, pay.AmountPaid, pay.PaidAt,
                                  d.ReceiptCode, d.PickupStatus, d.CollectedAt
                           FROM Orders o
                           JOIN Users u ON o.CustomerID = u.UserID
                           JOIN CityNodes cn ON o.NodeID = cn.NodeID
                           JOIN OrderItems oi ON o.OrderID = oi.OrderID
                           JOIN Produce p ON oi.ProduceID = p.ProduceID
                           JOIN Payments pay ON o.OrderID = pay.OrderID
                           JOIN Deliveries d ON o.OrderID = d.OrderID
                           WHERE o.OrderID = @OrderID AND o.CustomerID = @CustomerID;";

            using SqlCommand cmd = new SqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@OrderID", orderId);
            cmd.Parameters.AddWithValue("@CustomerID", customerId);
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

        public void CancelOrder(int orderId, int customerId)
        {
            CancelOrderCore(orderId, customerId);
        }

        public void CancelOrderByAdmin(int orderId)
        {
            CancelOrderCore(orderId, null);
        }

        private void CancelOrderCore(int orderId, int? customerId)
        {
            using SqlConnection conn = OpenConn();
            using SqlTransaction transaction = conn.BeginTransaction();
            try
            {
                string statusSql = @"SELECT d.PickupStatus
                                     FROM Orders o
                                     JOIN Deliveries d WITH (UPDLOCK, HOLDLOCK) ON o.OrderID = d.OrderID
                                     WHERE o.OrderID = @OrderID
                                       AND (@CustomerID IS NULL OR o.CustomerID = @CustomerID);";
                using SqlCommand statusCmd = new SqlCommand(statusSql, conn, transaction);
                statusCmd.Parameters.AddWithValue("@OrderID", orderId);
                statusCmd.Parameters.Add(new SqlParameter("@CustomerID", SqlDbType.Int)
                {
                    Value = customerId.HasValue ? (object)customerId.Value : DBNull.Value
                });
                string? status = statusCmd.ExecuteScalar()?.ToString();

                if (status == null)
                    throw new Exception("Order was not found.");
                if (status != "ReadyForPickup")
                    throw new Exception("This order can no longer be cancelled.");

                string stockSql = @"SELECT o.NodeID, oi.ProduceID, oi.QuantityKg
                                    FROM Orders o
                                    JOIN OrderItems oi ON o.OrderID = oi.OrderID
                                    WHERE o.OrderID = @OrderID;";
                using SqlCommand stockCmd = new SqlCommand(stockSql, conn, transaction);
                stockCmd.Parameters.AddWithValue("@OrderID", orderId);
                using SqlDataReader reader = stockCmd.ExecuteReader();
                if (!reader.Read())
                    throw new Exception("Order details were not found.");

                int nodeId = Convert.ToInt32(reader["NodeID"]);
                int produceId = Convert.ToInt32(reader["ProduceID"]);
                decimal quantityKg = Convert.ToDecimal(reader["QuantityKg"]);
                reader.Close();

                using (SqlCommand stockUpdate = new SqlCommand(
                    @"UPDATE NodeInventory SET AvailableKg = AvailableKg + @QuantityKg
                      WHERE NodeID = @NodeID AND ProduceID = @ProduceID;",
                    conn, transaction))
                {
                    stockUpdate.Parameters.AddWithValue("@NodeID", nodeId);
                    stockUpdate.Parameters.AddWithValue("@ProduceID", produceId);
                    stockUpdate.Parameters.AddWithValue("@QuantityKg", quantityKg);
                    stockUpdate.ExecuteNonQuery();
                }

                using (SqlCommand cancelCmd = new SqlCommand(
                    @"UPDATE Deliveries
                      SET PickupStatus = 'Cancelled', CollectedAt = NULL
                      WHERE OrderID = @OrderID AND PickupStatus = 'ReadyForPickup';", conn, transaction))
                {
                    cancelCmd.Parameters.AddWithValue("@OrderID", orderId);
                    if (cancelCmd.ExecuteNonQuery() != 1)
                        throw new InvalidOperationException("The order status changed; refresh and try again.");
                }

                transaction.Commit();
            }
            catch
            {
                transaction.Rollback();
                throw;
            }
        }

        public DataTable GetAllOrders()
        {
            using SqlConnection conn = OpenConn();
            string sql = @"SELECT o.OrderID, o.OrderDate, o.TotalAmount,
                                  u.FullName AS CustomerName, cn.AreaName,
                                  p.ProduceName, oi.QuantityKg,
                                  d.ReceiptCode, d.PickupStatus
                           FROM Orders o
                           JOIN Users u ON o.CustomerID = u.UserID
                           JOIN CityNodes cn ON o.NodeID = cn.NodeID
                           JOIN OrderItems oi ON o.OrderID = oi.OrderID
                           JOIN Produce p ON oi.ProduceID = p.ProduceID
                           JOIN Deliveries d ON o.OrderID = d.OrderID
                           ORDER BY o.OrderDate DESC;";
            using SqlDataAdapter da = new SqlDataAdapter(sql, conn);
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

        public DataTable GetSupplyBatches(int zameendarId)
        {
            using SqlConnection conn = OpenConn();
            string sql = @"SELECT sb.BatchID, u.FullName AS FarmerName, cn.AreaName,
                                  p.ProduceName, sb.SuppliedKg, sb.HarvestDate, sb.ExpiryDate, sb.Status
                           FROM SupplyBatches sb
                           JOIN Users u ON sb.ZameendarID = u.UserID
                           JOIN CityNodes cn ON sb.NodeID = cn.NodeID
                           JOIN Produce p ON sb.ProduceID = p.ProduceID
                           WHERE sb.ZameendarID = @ZameendarID
                           ORDER BY sb.BatchID DESC;";
            using SqlCommand cmd = new SqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@ZameendarID", zameendarId);
            using SqlDataAdapter da = new SqlDataAdapter(cmd);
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
            string sql = @"SELECT a.AlertID, a.NodeID, a.ProduceID, a.Message, a.CreatedAt,
                                  n.AreaName, p.ProduceName
                           FROM InventoryAlerts a
                           JOIN CityNodes n ON a.NodeID = n.NodeID
                           JOIN Produce p ON a.ProduceID = p.ProduceID
                           WHERE a.IsRead = 0
                           ORDER BY a.CreatedAt DESC;";
            using SqlDataAdapter da = new SqlDataAdapter(sql, conn);
            DataTable dt = new DataTable();
            da.Fill(dt);
            return dt;
        }

        public void MarkNotificationsRead()
        {
            using SqlConnection conn = OpenConn();
            using SqlCommand cmd = new SqlCommand("UPDATE InventoryAlerts SET IsRead = 1 WHERE IsRead = 0;", conn);
            cmd.ExecuteNonQuery();
        }

        public int GetUnreadMessageCount(int userId)
        {
            using SqlConnection conn = OpenConn();
            using SqlCommand cmd = new SqlCommand(
                "SELECT COUNT(*) FROM SupportMessages WHERE ReceiverID = @UserID AND IsRead = 0;", conn);
            cmd.Parameters.AddWithValue("@UserID", userId);
            return Convert.ToInt32(cmd.ExecuteScalar());
        }

        public DataTable GetUnreadMessages(int userId)
        {
            using SqlConnection conn = OpenConn();
            string sql = @"SELECT m.MessageID, s.FullName AS SenderName, m.Subject, m.MessageText, m.SentAt
                           FROM SupportMessages m
                           JOIN Users s ON m.SenderID = s.UserID
                           WHERE m.ReceiverID = @UserID AND m.IsRead = 0
                           ORDER BY m.SentAt DESC;";
            using SqlCommand cmd = new SqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@UserID", userId);
            using SqlDataAdapter da = new SqlDataAdapter(cmd);
            DataTable dt = new DataTable();
            da.Fill(dt);
            return dt;
        }

        public void MarkUserMessagesRead(int userId)
        {
            using SqlConnection conn = OpenConn();
            using SqlCommand cmd = new SqlCommand(
                "UPDATE SupportMessages SET IsRead = 1 WHERE ReceiverID = @UserID AND IsRead = 0;", conn);
            cmd.Parameters.AddWithValue("@UserID", userId);
            cmd.ExecuteNonQuery();
        }

        public DataTable GetMessageContacts()
        {
            using SqlConnection conn = OpenConn();
            string sql = "SELECT UserID, FullName, Role FROM Users WHERE Role <> 'Admin' ORDER BY FullName;";
            using SqlDataAdapter da = new SqlDataAdapter(sql, conn);
            DataTable dt = new DataTable();
            da.Fill(dt);
            return dt;
        }

        public DataTable GetUserMessages(int userId, string role)
        {
            using SqlConnection conn = OpenConn();
            string sql = role == "Admin"
                ? @"SELECT m.MessageID, s.FullName AS SenderName, s.UserID AS SenderID,
                           r.FullName AS ReceiverName, r.UserID AS ReceiverID,
                           m.Subject, m.MessageText, m.SentAt
                    FROM SupportMessages m
                    JOIN Users s ON m.SenderID = s.UserID
                    JOIN Users r ON m.ReceiverID = r.UserID
                    ORDER BY m.SentAt DESC;"
                : @"SELECT m.MessageID, s.FullName AS SenderName, s.UserID AS SenderID,
                           r.FullName AS ReceiverName, r.UserID AS ReceiverID,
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