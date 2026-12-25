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
        private const string GenericSqlErrorMessage = "Something went wrong, please try again.";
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
            try
            {
                conn.Open();
            }
            catch (SqlException exception)
            {
                conn.Dispose();
                throw TranslateSqlException(exception);
            }
            return conn;
        }

        private static T ExecuteSql<T>(Func<T> operation)
        {
            try
            {
                return operation();
            }
            catch (SqlException exception)
            {
                throw TranslateSqlException(exception);
            }
        }

        private static void ExecuteSql(Action operation)
        {
            try
            {
                operation();
            }
            catch (SqlException exception)
            {
                throw TranslateSqlException(exception);
            }
        }

        private static int ExecuteNonQuery(SqlCommand command) =>
            ExecuteSql(() => command.ExecuteNonQuery());

        private static object? ExecuteScalar(SqlCommand command) =>
            ExecuteSql(() => command.ExecuteScalar());

        private static SqlDataReader ExecuteReader(SqlCommand command) =>
            ExecuteSql(() => command.ExecuteReader());

        private static bool Read(SqlDataReader reader) =>
            ExecuteSql(() => reader.Read());

        private static void Fill(SqlDataAdapter adapter, DataTable table) =>
            ExecuteSql(() => adapter.Fill(table));

        private static SqlTransaction BeginTransaction(SqlConnection connection) =>
            ExecuteSql(() => connection.BeginTransaction());

        private static void Commit(SqlTransaction transaction) =>
            ExecuteSql(() => transaction.Commit());

        private static void Rollback(SqlTransaction transaction) =>
            ExecuteSql(() => transaction.Rollback());

        private static Exception TranslateSqlException(SqlException exception)
        {
            foreach (SqlError error in exception.Errors)
            {
                if (error.Number >= 50000)
                    return new BusinessRuleException(error.Message, exception);
            }

            return new Exception(GenericSqlErrorMessage, exception);
        }

        private DataTable ExecuteStoredProcedureTable(string procedureName, params SqlParameter[] parameters)
        {
            using SqlConnection conn = OpenConn();
            using SqlCommand cmd = new SqlCommand(procedureName, conn);
            cmd.CommandType = CommandType.StoredProcedure;
            cmd.Parameters.AddRange(parameters);

            using SqlDataAdapter da = new SqlDataAdapter(cmd);
            DataTable dt = new DataTable();
            Fill(da, dt);
            return dt;
        }

        private static SqlParameter SearchTermParameter(string? searchTerm)
        {
            return new SqlParameter("@SearchTerm", SqlDbType.NVarChar, 120)
            {
                Value = string.IsNullOrWhiteSpace(searchTerm) ? DBNull.Value : searchTerm.Trim()
            };
        }

        public void RegisterUser(string fullName, string email, string password, string phone, string role,
            string cityArea, Zameendar? farmerDetails)
        {
            using SqlConnection conn = OpenConn();
            using SqlCommand cmd = new SqlCommand("dbo.sp_RegisterUser", conn);
            cmd.CommandType = CommandType.StoredProcedure;

            string passwordHash = _passwordHasher.HashPassword(new Customer(), password);
            cmd.Parameters.Add("@FullName", SqlDbType.NVarChar, 100).Value = fullName.Trim();
            cmd.Parameters.Add("@Email", SqlDbType.NVarChar, 100).Value = email.Trim().ToLowerInvariant();
            cmd.Parameters.Add("@Password", SqlDbType.NVarChar, 256).Value = passwordHash;
            cmd.Parameters.Add("@Phone", SqlDbType.NVarChar, 20).Value = phone.Trim();
            cmd.Parameters.Add("@Role", SqlDbType.NVarChar, 20).Value = role;
            cmd.Parameters.Add("@CityArea", SqlDbType.NVarChar, 100).Value = cityArea.Trim();
            cmd.Parameters.Add("@FarmLocation", SqlDbType.NVarChar, 150).Value =
                farmerDetails == null ? DBNull.Value : farmerDetails.FarmLocation;
            cmd.Parameters.Add("@ProduceTypes", SqlDbType.NVarChar, 500).Value =
                farmerDetails == null ? DBNull.Value : farmerDetails.ProduceTypes;
            cmd.Parameters.Add("@YearsFarmingExperience", SqlDbType.Int).Value =
                farmerDetails == null ? DBNull.Value : farmerDetails.YearsFarmingExperience;
            ExecuteNonQuery(cmd);
        }

        public bool EmailExists(string email)
        {
            using SqlConnection conn = OpenConn();
            using SqlCommand cmd = new SqlCommand(
                "SELECT COUNT(*) FROM Users WHERE LOWER(Email) = LOWER(@Email);", conn);
            cmd.Parameters.AddWithValue("@Email", email.Trim());
            return Convert.ToInt32(ExecuteScalar(cmd)) > 0;
        }

        public bool IsValidCityArea(string cityArea)
        {
            using SqlConnection conn = OpenConn();
            using SqlCommand cmd = new SqlCommand(
                "SELECT COUNT(*) FROM CityNodes WHERE CityName + ' - ' + AreaName = @CityArea;", conn);
            cmd.Parameters.AddWithValue("@CityArea", cityArea.Trim());
            return Convert.ToInt32(ExecuteScalar(cmd)) > 0;
        }

        public bool IsUserActive(int userId)
        {
            using SqlConnection conn = OpenConn();
            using SqlCommand cmd = new SqlCommand(
                "SELECT COUNT(*) FROM dbo.Users WHERE UserID = @UserID AND IsActive = 1;", conn);
            cmd.Parameters.Add("@UserID", SqlDbType.Int).Value = userId;
            return Convert.ToInt32(ExecuteScalar(cmd)) == 1;
        }

        public User? Login(string email, string password)
        {
            using SqlConnection conn = OpenConn();
            string sql = @"SELECT UserID, FullName, Email, Phone, Role, CityArea, Password,
                                  LoginLockoutEnd
                           FROM Users
                           WHERE Email = @Email
                             AND IsActive = 1
                             AND (Role <> 'Zameendar' OR FarmerApprovalStatus = 'Approved');";

            using SqlCommand cmd = new SqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@Email", email.Trim());

            User user;
            string storedPassword;
            DateTime? lockoutEnd;
            using (SqlDataReader r = ExecuteReader(cmd))
            {
                if (!Read(r)) return null;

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
                lockoutEnd = r["LoginLockoutEnd"] == DBNull.Value
                    ? null
                    : Convert.ToDateTime(r["LoginLockoutEnd"]);
            }

            if (lockoutEnd > DateTime.UtcNow)
                return null;

            PasswordVerificationResult verification =
                _passwordHasher.VerifyHashedPassword(user, storedPassword, password);
            if (verification == PasswordVerificationResult.Failed)
            {
                RecordFailedLogin(conn, user.UserId);
                return null;
            }

            using SqlCommand update = new SqlCommand(
                verification == PasswordVerificationResult.SuccessRehashNeeded
                    ? @"UPDATE dbo.Users
                        SET Password = @Password, FailedLoginAttempts = 0,
                            LoginAttemptWindowStart = NULL, LoginLockoutEnd = NULL
                        WHERE UserID = @UserID AND IsActive = 1;"
                    : @"UPDATE dbo.Users
                        SET FailedLoginAttempts = 0,
                            LoginAttemptWindowStart = NULL, LoginLockoutEnd = NULL
                        WHERE UserID = @UserID AND IsActive = 1;",
                conn);
            if (verification == PasswordVerificationResult.SuccessRehashNeeded)
            {
                update.Parameters.Add("@Password", SqlDbType.NVarChar, 256).Value =
                    _passwordHasher.HashPassword(user, password);
            }
            update.Parameters.Add("@UserID", SqlDbType.Int).Value = user.UserId;
            if (ExecuteNonQuery(update) != 1)
                return null;

            return user;
        }

        private static void RecordFailedLogin(SqlConnection conn, int userId)
        {
            const string sql = @"
DECLARE @Now DATETIME2(7) = SYSUTCDATETIME();
;WITH LoginAttempt AS
(
    SELECT UserID,
           CASE
               WHEN LoginAttemptWindowStart IS NULL
                 OR LoginAttemptWindowStart <= DATEADD(MINUTE, -15, @Now)
               THEN 1
               ELSE FailedLoginAttempts + 1
           END AS AttemptCount,
           CASE
               WHEN LoginAttemptWindowStart IS NULL
                 OR LoginAttemptWindowStart <= DATEADD(MINUTE, -15, @Now)
               THEN @Now
               ELSE LoginAttemptWindowStart
           END AS WindowStart
    FROM dbo.Users WITH (UPDLOCK, ROWLOCK)
    WHERE UserID = @UserID
      AND IsActive = 1
      AND (LoginLockoutEnd IS NULL OR LoginLockoutEnd <= @Now)
)
UPDATE u
SET FailedLoginAttempts = a.AttemptCount,
    LoginAttemptWindowStart = a.WindowStart,
    LoginLockoutEnd = CASE
        WHEN a.AttemptCount >= 5 THEN DATEADD(MINUTE, 15, @Now)
        ELSE NULL
    END
FROM dbo.Users u
JOIN LoginAttempt a ON a.UserID = u.UserID;";
            using SqlCommand cmd = new SqlCommand(sql, conn);
            cmd.Parameters.Add("@UserID", SqlDbType.Int).Value = userId;
            ExecuteNonQuery(cmd);
        }

        public void UpdateProfile(int userId, string fullName, string phone, string cityArea)
        {
            using SqlConnection conn = OpenConn();
            using SqlCommand cmd = new SqlCommand("dbo.sp_UpdateUserProfile", conn);
            cmd.CommandType = CommandType.StoredProcedure;
            cmd.Parameters.Add("@UserID", SqlDbType.Int).Value = userId;
            cmd.Parameters.Add("@FullName", SqlDbType.NVarChar, 100).Value = fullName.Trim();
            cmd.Parameters.Add("@Phone", SqlDbType.NVarChar, 20).Value = phone.Trim();
            cmd.Parameters.Add("@CityArea", SqlDbType.NVarChar, 100).Value = cityArea.Trim();
            ExecuteNonQuery(cmd);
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

            ExecuteNonQuery(cmd);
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

            ExecuteNonQuery(cmd);
            return Convert.ToInt32(result.Value);
        }

        public DataTable SearchProduce(int nodeId, int categoryId)
        {
            using SqlConnection conn = OpenConn();
            string sql = @"SELECT p.ProduceID, p.ProduceName, p.ImageUrl, p.Description, c.CategoryName,
                                  pp.RetailPricePerKg, ISNULL(ni.AvailableKg, 0) AS AvailableKg
                           FROM Produce p
                           JOIN Categories c ON p.CategoryID = c.CategoryID
                           JOIN ProducePrices pp ON p.ProduceID = pp.ProduceID AND pp.IsCurrent = 1
                           LEFT JOIN NodeInventory ni ON ni.ProduceID = p.ProduceID AND ni.NodeID = @NodeID
                           WHERE p.IsActive = 1";

            if (categoryId > 0) sql += " AND p.CategoryID = @CategoryID";

            using SqlCommand cmd = new SqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@NodeID", nodeId);
            if (categoryId > 0) cmd.Parameters.AddWithValue("@CategoryID", categoryId);

            using SqlDataAdapter da = new SqlDataAdapter(cmd);
            DataTable dt = new DataTable();
            Fill(da, dt);
            return dt;
        }

        public DataTable SearchProduce(int nodeId, string keyword)
        {
            using SqlConnection conn = OpenConn();
            string sql = @"SELECT p.ProduceID, p.ProduceName, p.ImageUrl, p.Description, c.CategoryName,
                                  pp.RetailPricePerKg, ISNULL(ni.AvailableKg, 0) AS AvailableKg
                           FROM Produce p
                           JOIN Categories c ON p.CategoryID = c.CategoryID
                           JOIN ProducePrices pp ON p.ProduceID = pp.ProduceID AND pp.IsCurrent = 1
                           LEFT JOIN NodeInventory ni ON ni.ProduceID = p.ProduceID AND ni.NodeID = @NodeID
                           WHERE p.IsActive = 1
                             AND (p.ProduceName LIKE @Kw OR c.CategoryName LIKE @Kw);";

            using SqlCommand cmd = new SqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@NodeID", nodeId);
            cmd.Parameters.AddWithValue("@Kw", "%" + keyword.Trim() + "%");

            using SqlDataAdapter da = new SqlDataAdapter(cmd);
            DataTable dt = new DataTable();
            Fill(da, dt);
            return dt;
        }

        public DataTable GetCategories()
        {
            using SqlConnection conn = OpenConn();
            using SqlDataAdapter da = new SqlDataAdapter(
                "SELECT CategoryID, CategoryName FROM Categories ORDER BY CategoryName;", conn);
            DataTable dt = new DataTable();
            Fill(da, dt);
            return dt;
        }

        public DataTable GetProduceItems()
        {
            using SqlConnection conn = OpenConn();
            string sql = "SELECT ProduceID, ProduceName FROM Produce WHERE IsActive = 1 ORDER BY ProduceName;";
            using SqlDataAdapter da = new SqlDataAdapter(sql, conn);
            DataTable dt = new DataTable();
            Fill(da, dt);
            return dt;
        }

        public DataTable GetCityNodes()
        {
            using SqlConnection conn = OpenConn();
            string sql = @"SELECT NodeID, CityName, AreaName,
                                  CONVERT(VARCHAR(5), OpenTime, 108) AS OpenTime,
                                  CONVERT(VARCHAR(5), CloseTime, 108) AS CloseTime,
                                  DaysOpen
                           FROM CityNodes WHERE IsActive = 1 ORDER BY NodeID;";
            using SqlDataAdapter da = new SqlDataAdapter(sql, conn);
            DataTable dt = new DataTable();
            Fill(da, dt);
            return dt;
        }

        public int GetPendingProductRequestCount(int farmerId)
        {
            using SqlConnection conn = OpenConn();
            using SqlCommand cmd = new SqlCommand(
                "SELECT COUNT(*) FROM ProductRequests WHERE FarmerID = @FarmerID AND Status = 'Pending';", conn);
            cmd.Parameters.AddWithValue("@FarmerID", farmerId);
            return Convert.ToInt32(ExecuteScalar(cmd));
        }

        public int GetPendingAdminProductRequestCount()
        {
            using SqlConnection conn = OpenConn();
            using SqlCommand cmd = new SqlCommand(
                "SELECT COUNT(*) FROM ProductRequests WHERE Status = 'Pending';", conn);
            return Convert.ToInt32(ExecuteScalar(cmd));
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
            Fill(da, dt);
            return dt;
        }

        public void SubmitProductRequest(int farmerId, string produceName, int categoryId, string imageUrl,
            string description, decimal farmPricePerKg, decimal retailPricePerKg)
        {
            using SqlConnection conn = OpenConn();
            using SqlCommand cmd = new SqlCommand("dbo.sp_SubmitProductRequest", conn);
            cmd.CommandType = CommandType.StoredProcedure;
            cmd.Parameters.Add("@FarmerID", SqlDbType.Int).Value = farmerId;
            cmd.Parameters.Add("@ProduceName", SqlDbType.NVarChar, 80).Value = produceName.Trim();
            cmd.Parameters.Add("@CategoryID", SqlDbType.Int).Value = categoryId;
            cmd.Parameters.Add("@ImageUrl", SqlDbType.NVarChar, 300).Value = imageUrl.Trim();
            cmd.Parameters.Add("@Description", SqlDbType.NVarChar, 500).Value = description.Trim();
            cmd.Parameters.Add("@FarmPricePerKg", SqlDbType.Decimal).Value = farmPricePerKg;
            cmd.Parameters.Add("@RetailPricePerKg", SqlDbType.Decimal).Value = retailPricePerKg;
            cmd.Parameters["@FarmPricePerKg"].Precision = 10;
            cmd.Parameters["@FarmPricePerKg"].Scale = 2;
            cmd.Parameters["@RetailPricePerKg"].Precision = 10;
            cmd.Parameters["@RetailPricePerKg"].Scale = 2;
            ExecuteNonQuery(cmd);
        }

        public void CancelProductRequest(int requestId, int farmerId)
        {
            using SqlConnection conn = OpenConn();
            using SqlCommand cmd = new SqlCommand("dbo.sp_CancelProductRequest", conn);
            cmd.CommandType = CommandType.StoredProcedure;
            cmd.Parameters.Add("@RequestID", SqlDbType.Int).Value = requestId;
            cmd.Parameters.Add("@FarmerID", SqlDbType.Int).Value = farmerId;
            ExecuteNonQuery(cmd);
        }

        public void ReviewProductRequest(int requestId, int adminId, bool approve, string adminNote)
        {
            using SqlConnection conn = OpenConn();
            using SqlCommand cmd = new SqlCommand("dbo.sp_ReviewProductRequest", conn);
            cmd.CommandType = CommandType.StoredProcedure;
            cmd.Parameters.Add("@RequestID", SqlDbType.Int).Value = requestId;
            cmd.Parameters.Add("@AdminID", SqlDbType.Int).Value = adminId;
            cmd.Parameters.Add("@Approve", SqlDbType.Bit).Value = approve;
            cmd.Parameters.Add("@AdminNote", SqlDbType.NVarChar, 300).Value = adminNote.Trim();
            ExecuteNonQuery(cmd);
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
            Fill(da, dt);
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
            return Convert.ToInt32(ExecuteScalar(cmd));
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
            ExecuteNonQuery(cmd);
        }

        public void CreateAnnouncement(int adminId, string title, string messageText, string audience)
        {
            using SqlConnection conn = OpenConn();
            using SqlCommand cmd = new SqlCommand("dbo.sp_CreateAnnouncement", conn);
            cmd.CommandType = CommandType.StoredProcedure;
            cmd.Parameters.Add("@Title", SqlDbType.NVarChar, 100).Value = title.Trim();
            cmd.Parameters.Add("@MessageText", SqlDbType.NVarChar, 1000).Value = messageText.Trim();
            cmd.Parameters.Add("@Audience", SqlDbType.NVarChar, 20).Value = audience;
            cmd.Parameters.Add("@CreatedBy", SqlDbType.Int).Value = adminId;
            ExecuteNonQuery(cmd);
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

            ExecuteNonQuery(cmd);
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
            Fill(da, dt);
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
            Fill(da, dt);
            return dt;
        }

        public DataTable SearchCustomerOrders(int customerId, string status, string? searchTerm, int pageNumber)
        {
            return ExecuteStoredProcedureTable("dbo.sp_SearchCustomerOrders",
                new SqlParameter("@CustomerID", SqlDbType.Int) { Value = customerId },
                new SqlParameter("@Status", SqlDbType.NVarChar, 30) { Value = status },
                SearchTermParameter(searchTerm),
                new SqlParameter("@PageNumber", SqlDbType.Int) { Value = pageNumber },
                new SqlParameter("@PageSize", SqlDbType.Int) { Value = 20 });
        }

        public DataTable SearchManagerOrders(int managerId, string status, string? searchTerm, int pageNumber)
        {
            return ExecuteStoredProcedureTable("dbo.sp_SearchManagerOrders",
                new SqlParameter("@ManagerID", SqlDbType.Int) { Value = managerId },
                new SqlParameter("@Status", SqlDbType.NVarChar, 30) { Value = status },
                SearchTermParameter(searchTerm),
                new SqlParameter("@PageNumber", SqlDbType.Int) { Value = pageNumber },
                new SqlParameter("@PageSize", SqlDbType.Int) { Value = 20 });
        }

        public DataTable SearchAdminOrders(string status, string? searchTerm, int pageNumber)
        {
            return ExecuteStoredProcedureTable("dbo.sp_SearchAdminOrders",
                new SqlParameter("@Status", SqlDbType.NVarChar, 30) { Value = status },
                SearchTermParameter(searchTerm),
                new SqlParameter("@PageNumber", SqlDbType.Int) { Value = pageNumber },
                new SqlParameter("@PageSize", SqlDbType.Int) { Value = 20 });
        }

        public DataRow? GetLatestCustomerOrder(int customerId)
        {
            using SqlConnection conn = OpenConn();
            string sql = @"SELECT TOP (1)
                                  o.OrderID, o.OrderDate, o.TotalAmount,
                                  cn.CityName, cn.AreaName, d.ReceiptCode, d.PickupStatus,
                                  STUFF((
                                      SELECT N', ' + p2.ProduceName + N' ('
                                          + CONVERT(NVARCHAR(30), oi2.QuantityKg) + N' Kg)'
                                      FROM dbo.OrderItems oi2
                                      JOIN dbo.Produce p2 ON p2.ProduceID = oi2.ProduceID
                                      WHERE oi2.OrderID = o.OrderID
                                      ORDER BY p2.ProduceName
                                      FOR XML PATH(''), TYPE
                                  ).value('.', 'NVARCHAR(MAX)'), 1, 2, N'') AS ItemsSummary
                           FROM dbo.Orders o
                           JOIN dbo.CityNodes cn ON cn.NodeID = o.NodeID
                           JOIN dbo.Deliveries d ON d.OrderID = o.OrderID
                           WHERE o.CustomerID = @CustomerID
                           ORDER BY o.OrderDate DESC, o.OrderID DESC;";
            using SqlCommand cmd = new SqlCommand(sql, conn);
            cmd.Parameters.Add("@CustomerID", SqlDbType.Int).Value = customerId;
            using SqlDataAdapter da = new SqlDataAdapter(cmd);
            DataTable dt = new DataTable();
            Fill(da, dt);
            return dt.Rows.Count == 0 ? null : dt.Rows[0];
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
            using SqlTransaction transaction = BeginTransaction(conn);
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
                string? status = ExecuteScalar(statusCmd)?.ToString();

                if (status == null)
                    throw new BusinessRuleException("Order was not found.");
                if (status != "ReadyForPickup")
                    throw new BusinessRuleException("This order can no longer be cancelled.");

                string stockSql = @"SELECT o.NodeID, oi.ProduceID, oi.QuantityKg
                                    FROM Orders o
                                    JOIN OrderItems oi ON o.OrderID = oi.OrderID
                                    WHERE o.OrderID = @OrderID;";
                using SqlCommand stockCmd = new SqlCommand(stockSql, conn, transaction);
                stockCmd.Parameters.AddWithValue("@OrderID", orderId);
                using SqlDataReader reader = ExecuteReader(stockCmd);
                if (!Read(reader))
                    throw new BusinessRuleException("Order details were not found.");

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
                    ExecuteNonQuery(stockUpdate);
                }

                using (SqlCommand cancelCmd = new SqlCommand(
                    @"UPDATE Deliveries
                      SET PickupStatus = 'Cancelled', CollectedAt = NULL
                      WHERE OrderID = @OrderID AND PickupStatus = 'ReadyForPickup';", conn, transaction))
                {
                    cancelCmd.Parameters.AddWithValue("@OrderID", orderId);
                    if (ExecuteNonQuery(cancelCmd) != 1)
                        throw new BusinessRuleException("The order status changed; refresh and try again.");
                }

                Commit(transaction);
            }
            catch
            {
                Rollback(transaction);
                throw;
            }
        }

        public DataTable GetAdminOrders(string status, string? searchTerm, int pageNumber)
        {
            return SearchAdminOrders(status, searchTerm, pageNumber);
        }

        public void AddSupplyBatch(int zameendarId, int nodeId, int produceId, decimal suppliedKg, DateTime harvestDate, DateTime expiryDate)
        {
            using SqlConnection conn = OpenConn();
            using SqlCommand cmd = new SqlCommand("dbo.sp_AddSupplyBatch", conn);
            cmd.CommandType = CommandType.StoredProcedure;
            cmd.Parameters.Add("@ZameendarID", SqlDbType.Int).Value = zameendarId;
            cmd.Parameters.Add("@NodeID", SqlDbType.Int).Value = nodeId;
            cmd.Parameters.Add("@ProduceID", SqlDbType.Int).Value = produceId;
            cmd.Parameters.Add("@SuppliedKg", SqlDbType.Decimal).Value = suppliedKg;
            cmd.Parameters["@SuppliedKg"].Precision = 10;
            cmd.Parameters["@SuppliedKg"].Scale = 2;
            cmd.Parameters.Add("@HarvestDate", SqlDbType.Date).Value = harvestDate.Date;
            cmd.Parameters.Add("@ExpiryDate", SqlDbType.Date).Value = expiryDate.Date;
            ExecuteNonQuery(cmd);
        }

        public DataTable SearchFarmerBatches(int farmerId, string? searchTerm, int pageNumber)
        {
            return ExecuteStoredProcedureTable("dbo.sp_SearchFarmerBatches",
                new SqlParameter("@FarmerID", SqlDbType.Int) { Value = farmerId },
                SearchTermParameter(searchTerm),
                new SqlParameter("@PageNumber", SqlDbType.Int) { Value = pageNumber },
                new SqlParameter("@PageSize", SqlDbType.Int) { Value = 20 });
        }

        public DataTable SearchManagerBatches(int managerId, string? searchTerm, int pageNumber)
        {
            return ExecuteStoredProcedureTable("dbo.sp_SearchManagerBatches",
                new SqlParameter("@ManagerID", SqlDbType.Int) { Value = managerId },
                SearchTermParameter(searchTerm),
                new SqlParameter("@PageNumber", SqlDbType.Int) { Value = pageNumber },
                new SqlParameter("@PageSize", SqlDbType.Int) { Value = 20 });
        }

        public DataTable GetFarmerBatchHubs()
        {
            return ExecuteStoredProcedureTable("dbo.sp_GetFarmerBatchHubs");
        }

        public DataTable GetManagerHub(int managerId)
        {
            return ExecuteStoredProcedureTable("dbo.sp_GetManagerHub",
                new SqlParameter("@ManagerID", SqlDbType.Int) { Value = managerId });
        }

        public DataTable GetPendingManagerBatches(int managerId)
        {
            return ExecuteStoredProcedureTable("dbo.sp_GetPendingManagerBatches",
                new SqlParameter("@ManagerID", SqlDbType.Int) { Value = managerId });
        }

        public int AddSupplyBatchForAllHubs(int zameendarId, int produceId, decimal suppliedKg,
            DateTime harvestDate, DateTime expiryDate)
        {
            using SqlConnection conn = OpenConn();
            using SqlCommand cmd = new SqlCommand("dbo.sp_AddSupplyBatchForAllHubs", conn);
            cmd.CommandType = CommandType.StoredProcedure;
            cmd.Parameters.Add("@ZameendarID", SqlDbType.Int).Value = zameendarId;
            cmd.Parameters.Add("@ProduceID", SqlDbType.Int).Value = produceId;
            SqlParameter weight = cmd.Parameters.Add("@SuppliedKg", SqlDbType.Decimal);
            weight.Precision = 10;
            weight.Scale = 2;
            weight.Value = suppliedKg;
            cmd.Parameters.Add("@HarvestDate", SqlDbType.Date).Value = harvestDate.Date;
            cmd.Parameters.Add("@ExpiryDate", SqlDbType.Date).Value = expiryDate.Date;
            SqlParameter batchesCreated = cmd.Parameters.Add("@BatchesCreated", SqlDbType.Int);
            batchesCreated.Direction = ParameterDirection.Output;
            ExecuteNonQuery(cmd);
            return Convert.ToInt32(batchesCreated.Value);
        }

        public void DeleteSupplyBatch(int batchId, int zameendarId)
        {
            using SqlConnection conn = OpenConn();
            using SqlCommand cmd = new SqlCommand("dbo.sp_DeleteSupplyBatch", conn);
            cmd.CommandType = CommandType.StoredProcedure;
            cmd.Parameters.Add("@BatchID", SqlDbType.Int).Value = batchId;
            cmd.Parameters.Add("@ZameendarID", SqlDbType.Int).Value = zameendarId;
            ExecuteNonQuery(cmd);
        }

        public void ApproveBatch(int batchId, int managerId)
        {
            using SqlConnection conn = OpenConn();
            using SqlCommand cmd = new SqlCommand("sp_ApproveBatch", conn);
            cmd.CommandType = CommandType.StoredProcedure;
            cmd.Parameters.AddWithValue("@BatchID", batchId);
            cmd.Parameters.AddWithValue("@ManagerID", managerId);
            ExecuteNonQuery(cmd);
        }

        public void VerifyReceipt(string receiptCode, int nodeId, int managerId)
        {
            using SqlConnection conn = OpenConn();
            using SqlCommand cmd = new SqlCommand("sp_VerifyReceipt", conn);
            cmd.CommandType = CommandType.StoredProcedure;
            cmd.Parameters.AddWithValue("@ReceiptCode", receiptCode.Trim().ToUpper());
            cmd.Parameters.AddWithValue("@NodeID", nodeId);
            cmd.Parameters.AddWithValue("@ManagerID", managerId);
            ExecuteNonQuery(cmd);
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
            Fill(da, dt);
            return dt;
        }

        public void MarkNotificationsRead()
        {
            using SqlConnection conn = OpenConn();
            using SqlCommand cmd = new SqlCommand("UPDATE InventoryAlerts SET IsRead = 1 WHERE IsRead = 0;", conn);
            ExecuteNonQuery(cmd);
        }

        public int GetUnreadMessageCount(int userId)
        {
            using SqlConnection conn = OpenConn();
            using SqlCommand cmd = new SqlCommand(
                "SELECT COUNT(*) FROM SupportMessages WHERE ReceiverID = @UserID AND IsRead = 0;", conn);
            cmd.Parameters.AddWithValue("@UserID", userId);
            return Convert.ToInt32(ExecuteScalar(cmd));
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
            Fill(da, dt);
            return dt;
        }

        public void MarkUserMessagesRead(int userId)
        {
            using SqlConnection conn = OpenConn();
            using SqlCommand cmd = new SqlCommand(
                "UPDATE SupportMessages SET IsRead = 1 WHERE ReceiverID = @UserID AND IsRead = 0;", conn);
            cmd.Parameters.AddWithValue("@UserID", userId);
            ExecuteNonQuery(cmd);
        }

        public DataTable GetMessageContacts()
        {
            using SqlConnection conn = OpenConn();
            string sql = @"SELECT UserID, FullName, Role
                           FROM Users
                           WHERE Role <> 'Admin' AND IsActive = 1
                           ORDER BY FullName;";
            using SqlDataAdapter da = new SqlDataAdapter(sql, conn);
            DataTable dt = new DataTable();
            Fill(da, dt);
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
            Fill(da, dt);
            return dt;
        }

        public void SendMessage(int senderId, int receiverId, string subject, string messageText)
        {
            if (string.IsNullOrWhiteSpace(subject) || subject.Length > 100
                || string.IsNullOrWhiteSpace(messageText) || messageText.Length > 500)
                throw new BusinessRuleException("Subject and message are required (subject up to 100 characters, message up to 500 characters).");

            using SqlConnection conn = OpenConn();
            using SqlTransaction transaction = BeginTransaction(conn);
            try
            {
                using SqlCommand senderCommand = new SqlCommand(
                    @"SELECT Role
                      FROM dbo.Users WITH (UPDLOCK, HOLDLOCK)
                      WHERE UserID = @SenderID AND IsActive = 1;", conn, transaction);
                senderCommand.Parameters.Add("@SenderID", SqlDbType.Int).Value = senderId;
                string? senderRole = ExecuteScalar(senderCommand)?.ToString();
                if (senderRole == null)
                    throw new BusinessRuleException("Your account is no longer active.");

                string receiverSql = senderRole == "Admin"
                    ? @"SELECT UserID
                        FROM dbo.Users WITH (UPDLOCK, HOLDLOCK)
                        WHERE UserID = @ReceiverID AND IsActive = 1 AND Role <> 'Admin';"
                    : @"SELECT TOP (1) UserID
                        FROM dbo.Users WITH (UPDLOCK, HOLDLOCK)
                        WHERE Role = 'Admin' AND IsActive = 1
                        ORDER BY UserID;";
                using SqlCommand receiverCommand = new SqlCommand(receiverSql, conn, transaction);
                if (senderRole == "Admin")
                    receiverCommand.Parameters.Add("@ReceiverID", SqlDbType.Int).Value = receiverId;

                object? receiverValue = ExecuteScalar(receiverCommand);
                if (receiverValue == null || receiverValue == DBNull.Value)
                    throw new BusinessRuleException(senderRole == "Admin"
                        ? "Select an active non-Admin recipient."
                        : "No active Admin is available to receive messages.");

                using SqlCommand insertCommand = new SqlCommand(
                    @"INSERT INTO dbo.SupportMessages (SenderID, ReceiverID, Subject, MessageText)
                      VALUES (@SenderID, @ReceiverID, @Subject, @MessageText);", conn, transaction);
                insertCommand.Parameters.Add("@SenderID", SqlDbType.Int).Value = senderId;
                insertCommand.Parameters.Add("@ReceiverID", SqlDbType.Int).Value =
                    Convert.ToInt32(receiverValue);
                insertCommand.Parameters.Add("@Subject", SqlDbType.NVarChar, 100).Value = subject.Trim();
                insertCommand.Parameters.Add("@MessageText", SqlDbType.NVarChar, 500).Value =
                    messageText.Trim();
                ExecuteNonQuery(insertCommand);
                Commit(transaction);
            }
            catch
            {
                Rollback(transaction);
                throw;
            }
        }

        public (decimal Revenue, decimal FarmCost, decimal NetProfit) GetProfitKpi()
        {
            using SqlConnection conn = OpenConn();
            string sql = "SELECT TotalRevenue, TotalFarmCost, NetProfit FROM vw_KPI_Profit;";
            using SqlCommand cmd = new SqlCommand(sql, conn);
            using SqlDataReader r = ExecuteReader(cmd);
            if (!Read(r)) return (0m, 0m, 0m);
            return (Convert.ToDecimal(r["TotalRevenue"]), Convert.ToDecimal(r["TotalFarmCost"]), Convert.ToDecimal(r["NetProfit"]));
        }

        public DataTable GetNodeSalesKpi()
        {
            using SqlConnection conn = OpenConn();
            string sql = @"SELECT NodeID, CityName, AreaName, TotalOrders, TotalSales,
                                  TotalProfit, SalesPercent, SalesRank
                           FROM dbo.vw_KPI_NodeSales
                           ORDER BY TotalSales DESC, CityName, AreaName;";
            using SqlDataAdapter da = new SqlDataAdapter(sql, conn);
            DataTable dt = new DataTable();
            Fill(da, dt);
            return dt;
        }

        public DataTable GetAdminDashboardCounts()
        {
            using SqlConnection conn = OpenConn();
            string sql = @"SELECT
                               (SELECT COUNT(*) FROM dbo.Orders) AS TotalOrders,
                               (SELECT COUNT(*) FROM dbo.Deliveries WHERE PickupStatus = 'ReadyForPickup') AS ReadyForPickup,
                               (SELECT COUNT(*) FROM dbo.Deliveries WHERE PickupStatus = 'Collected') AS Completed,
                               (SELECT COUNT(*) FROM dbo.Deliveries WHERE PickupStatus = 'Cancelled') AS Cancelled,
                               (SELECT COUNT(*) FROM dbo.ProductRequests WHERE Status = 'Pending') AS PendingProduceApprovals,
                               (SELECT COUNT(*) FROM dbo.InventoryAlerts WHERE IsRead = 0) AS OpenLowStockAlerts;";
            using SqlDataAdapter da = new SqlDataAdapter(sql, conn);
            DataTable dt = new DataTable();
            Fill(da, dt);
            return dt;
        }

        public DataTable GetNewestOpenLowStockAlerts()
        {
            using SqlConnection conn = OpenConn();
            string sql = @"SELECT TOP (5)
                                  a.AlertID, cn.CityName + ' - ' + cn.AreaName AS HubName,
                                  p.ProduceName, ni.AvailableKg, a.CreatedAt
                           FROM dbo.InventoryAlerts a
                           JOIN dbo.CityNodes cn ON cn.NodeID = a.NodeID
                           JOIN dbo.Produce p ON p.ProduceID = a.ProduceID
                           JOIN dbo.NodeInventory ni
                             ON ni.NodeID = a.NodeID AND ni.ProduceID = a.ProduceID
                           WHERE a.IsRead = 0
                           ORDER BY a.CreatedAt DESC, a.AlertID DESC;";
            using SqlDataAdapter da = new SqlDataAdapter(sql, conn);
            DataTable dt = new DataTable();
            Fill(da, dt);
            return dt;
        }

        public DataTable GetManagedHubs(string? searchTerm = null, int pageNumber = 1)
        {
            return ExecuteStoredProcedureTable("dbo.sp_SearchManagedHubs",
                SearchTermParameter(searchTerm),
                new SqlParameter("@PageNumber", SqlDbType.Int) { Value = pageNumber },
                new SqlParameter("@PageSize", SqlDbType.Int) { Value = 20 });
        }

        public DataRow? GetManagedHub(int nodeId)
        {
            using SqlConnection conn = OpenConn();
            string sql = @"SELECT NodeID, CityName, AreaName, ManagerID,
                                  CONVERT(VARCHAR(5), OpenTime, 108) AS OpenTime,
                                  CONVERT(VARCHAR(5), CloseTime, 108) AS CloseTime, DaysOpen
                           FROM dbo.CityNodes WHERE NodeID = @NodeID;";
            using SqlCommand cmd = new SqlCommand(sql, conn);
            cmd.Parameters.Add("@NodeID", SqlDbType.Int).Value = nodeId;
            using SqlDataAdapter da = new SqlDataAdapter(cmd);
            DataTable dt = new DataTable();
            Fill(da, dt);
            return dt.Rows.Count == 0 ? null : dt.Rows[0];
        }

        public DataTable GetAvailableNodeManagers(int? nodeId)
        {
            using SqlConnection conn = OpenConn();
            string sql = @"SELECT u.UserID, u.FullName
                           FROM dbo.Users u
                           WHERE u.Role = 'NodeManager' AND u.IsActive = 1
                             AND (
                                 (@NodeID IS NOT NULL AND u.UserID = (
                                     SELECT ManagerID FROM dbo.CityNodes WHERE NodeID = @NodeID
                                 ))
                                 OR NOT EXISTS (
                                     SELECT 1 FROM dbo.CityNodes assigned
                                     WHERE assigned.ManagerID = u.UserID AND assigned.IsActive = 1
                                 )
                             )
                           ORDER BY u.FullName;";
            using SqlCommand cmd = new SqlCommand(sql, conn);
            cmd.Parameters.Add("@NodeID", SqlDbType.Int).Value = nodeId.HasValue
                ? (object)nodeId.Value
                : DBNull.Value;
            using SqlDataAdapter da = new SqlDataAdapter(cmd);
            DataTable dt = new DataTable();
            Fill(da, dt);
            return dt;
        }

        public void AddHub(string cityName, string areaName, int managerId,
            TimeSpan openTime, TimeSpan closeTime, string daysOpen)
        {
            using SqlConnection conn = OpenConn();
            using SqlCommand cmd = new SqlCommand("dbo.sp_AddHub", conn);
            cmd.CommandType = CommandType.StoredProcedure;
            cmd.Parameters.Add("@CityName", SqlDbType.NVarChar, 50).Value = cityName.Trim();
            cmd.Parameters.Add("@AreaName", SqlDbType.NVarChar, 80).Value = areaName.Trim();
            cmd.Parameters.Add("@ManagerID", SqlDbType.Int).Value = managerId;
            cmd.Parameters.Add("@OpenTime", SqlDbType.Time).Value = openTime;
            cmd.Parameters.Add("@CloseTime", SqlDbType.Time).Value = closeTime;
            cmd.Parameters.Add("@DaysOpen", SqlDbType.NVarChar, 50).Value = daysOpen.Trim();
            ExecuteNonQuery(cmd);
        }

        public void UpdateHub(int nodeId, string cityName, string areaName, int managerId,
            TimeSpan openTime, TimeSpan closeTime, string daysOpen)
        {
            using SqlConnection conn = OpenConn();
            using SqlCommand cmd = new SqlCommand("dbo.sp_UpdateHub", conn);
            cmd.CommandType = CommandType.StoredProcedure;
            cmd.Parameters.Add("@NodeID", SqlDbType.Int).Value = nodeId;
            cmd.Parameters.Add("@CityName", SqlDbType.NVarChar, 50).Value = cityName.Trim();
            cmd.Parameters.Add("@AreaName", SqlDbType.NVarChar, 80).Value = areaName.Trim();
            cmd.Parameters.Add("@ManagerID", SqlDbType.Int).Value = managerId;
            cmd.Parameters.Add("@OpenTime", SqlDbType.Time).Value = openTime;
            cmd.Parameters.Add("@CloseTime", SqlDbType.Time).Value = closeTime;
            cmd.Parameters.Add("@DaysOpen", SqlDbType.NVarChar, 50).Value = daysOpen.Trim();
            ExecuteNonQuery(cmd);
        }

        public void DeleteHub(int nodeId)
        {
            using SqlConnection conn = OpenConn();
            using SqlCommand cmd = new SqlCommand("dbo.sp_DeleteHub", conn);
            cmd.CommandType = CommandType.StoredProcedure;
            cmd.Parameters.Add("@NodeID", SqlDbType.Int).Value = nodeId;
            ExecuteNonQuery(cmd);
        }

        public void RestoreHub(int nodeId)
        {
            using SqlConnection conn = OpenConn();
            using SqlCommand cmd = new SqlCommand("dbo.sp_RestoreHub", conn);
            cmd.CommandType = CommandType.StoredProcedure;
            cmd.Parameters.Add("@NodeID", SqlDbType.Int).Value = nodeId;
            ExecuteNonQuery(cmd);
        }

        public DataTable GetManagedProduce(string? searchTerm = null, int pageNumber = 1)
        {
            return ExecuteStoredProcedureTable("dbo.sp_SearchManagedProduce",
                SearchTermParameter(searchTerm),
                new SqlParameter("@PageNumber", SqlDbType.Int) { Value = pageNumber },
                new SqlParameter("@PageSize", SqlDbType.Int) { Value = 20 });
        }

        public DataRow? GetManagedProduceItem(int produceId)
        {
            using SqlConnection conn = OpenConn();
            string sql = @"SELECT p.ProduceID, p.ProduceName, p.CategoryID, p.ImageUrl,
                                  p.Description, pp.FarmPricePerKg, pp.RetailPricePerKg
                           FROM dbo.Produce p
                           LEFT JOIN dbo.ProducePrices pp
                             ON pp.ProduceID = p.ProduceID AND pp.IsCurrent = 1
                           WHERE p.ProduceID = @ProduceID;";
            using SqlCommand cmd = new SqlCommand(sql, conn);
            cmd.Parameters.Add("@ProduceID", SqlDbType.Int).Value = produceId;
            using SqlDataAdapter da = new SqlDataAdapter(cmd);
            DataTable dt = new DataTable();
            Fill(da, dt);
            return dt.Rows.Count == 0 ? null : dt.Rows[0];
        }

        public void UpdateProduce(int produceId, string produceName, int categoryId, string imageUrl,
            string description, decimal farmPrice, decimal retailPrice)
        {
            using SqlConnection conn = OpenConn();
            using SqlCommand cmd = new SqlCommand("dbo.sp_UpdateProduce", conn);
            cmd.CommandType = CommandType.StoredProcedure;
            cmd.Parameters.Add("@ProduceID", SqlDbType.Int).Value = produceId;
            cmd.Parameters.Add("@ProduceName", SqlDbType.NVarChar, 80).Value = produceName.Trim();
            cmd.Parameters.Add("@CategoryID", SqlDbType.Int).Value = categoryId;
            cmd.Parameters.Add("@ImageUrl", SqlDbType.NVarChar, 300).Value = imageUrl.Trim();
            cmd.Parameters.Add("@Description", SqlDbType.NVarChar, 500).Value = description.Trim();
            cmd.Parameters.Add("@FarmPricePerKg", SqlDbType.Decimal).Value = farmPrice;
            cmd.Parameters.Add("@RetailPricePerKg", SqlDbType.Decimal).Value = retailPrice;
            cmd.Parameters["@FarmPricePerKg"].Precision = 10;
            cmd.Parameters["@FarmPricePerKg"].Scale = 2;
            cmd.Parameters["@RetailPricePerKg"].Precision = 10;
            cmd.Parameters["@RetailPricePerKg"].Scale = 2;
            ExecuteNonQuery(cmd);
        }

        public void DeleteProduce(int produceId)
        {
            using SqlConnection conn = OpenConn();
            using SqlCommand cmd = new SqlCommand("dbo.sp_DeleteProduce", conn);
            cmd.CommandType = CommandType.StoredProcedure;
            cmd.Parameters.Add("@ProduceID", SqlDbType.Int).Value = produceId;
            ExecuteNonQuery(cmd);
        }

        public void RestoreProduce(int produceId)
        {
            using SqlConnection conn = OpenConn();
            using SqlCommand cmd = new SqlCommand("dbo.sp_RestoreProduce", conn);
            cmd.CommandType = CommandType.StoredProcedure;
            cmd.Parameters.Add("@ProduceID", SqlDbType.Int).Value = produceId;
            ExecuteNonQuery(cmd);
        }

        public DataTable GetManagedUsers(
            string? searchTerm = null,
            int pageNumber = 1,
            string? farmerApprovalStatus = null)
        {
            return ExecuteStoredProcedureTable("dbo.sp_SearchManagedUsers",
                SearchTermParameter(searchTerm),
                new SqlParameter("@PageNumber", SqlDbType.Int) { Value = pageNumber },
                new SqlParameter("@PageSize", SqlDbType.Int) { Value = 20 },
                new SqlParameter("@FarmerApprovalStatus", SqlDbType.NVarChar, 20)
                {
                    Value = string.IsNullOrWhiteSpace(farmerApprovalStatus)
                        ? DBNull.Value
                        : farmerApprovalStatus.Trim()
                });
        }

        public void ReviewFarmerRegistration(int userId, bool approve)
        {
            using SqlConnection conn = OpenConn();
            using SqlCommand cmd = new SqlCommand("dbo.sp_ReviewFarmerRegistration", conn);
            cmd.CommandType = CommandType.StoredProcedure;
            cmd.Parameters.Add("@UserID", SqlDbType.Int).Value = userId;
            cmd.Parameters.Add("@Approve", SqlDbType.Bit).Value = approve;
            ExecuteNonQuery(cmd);
        }

        public DataRow? GetManagedUser(int userId)
        {
            using SqlConnection conn = OpenConn();
            string sql = @"SELECT UserID, FullName, Email, Role, Phone, CityArea
                           FROM dbo.Users WHERE UserID = @UserID;";
            using SqlCommand cmd = new SqlCommand(sql, conn);
            cmd.Parameters.Add("@UserID", SqlDbType.Int).Value = userId;
            using SqlDataAdapter da = new SqlDataAdapter(cmd);
            DataTable dt = new DataTable();
            Fill(da, dt);
            return dt.Rows.Count == 0 ? null : dt.Rows[0];
        }

        public void AddManagedUser(string fullName, string email, string password, string phone,
            string role, string cityArea)
        {
            using SqlConnection conn = OpenConn();
            using SqlCommand cmd = new SqlCommand("dbo.sp_AddManagedUser", conn);
            cmd.CommandType = CommandType.StoredProcedure;
            User userForHashing = role switch
            {
                "Admin" => new Admin(),
                "NodeManager" => new NodeManager(),
                _ => throw new BusinessRuleException(
                    "Only Admin and NodeManager accounts can be added here.")
            };
            string passwordHash = _passwordHasher.HashPassword(userForHashing, password);
            cmd.Parameters.Add("@FullName", SqlDbType.NVarChar, 100).Value = fullName.Trim();
            cmd.Parameters.Add("@Email", SqlDbType.NVarChar, 100).Value = email.Trim().ToLowerInvariant();
            cmd.Parameters.Add("@Password", SqlDbType.NVarChar, 256).Value = passwordHash;
            cmd.Parameters.Add("@Phone", SqlDbType.NVarChar, 20).Value = phone.Trim();
            cmd.Parameters.Add("@Role", SqlDbType.NVarChar, 20).Value = role;
            cmd.Parameters.Add("@CityArea", SqlDbType.NVarChar, 100).Value = cityArea.Trim();
            ExecuteNonQuery(cmd);
        }

        public void UpdateManagedUser(int userId, string fullName, string phone, string cityArea)
        {
            using SqlConnection conn = OpenConn();
            using SqlCommand cmd = new SqlCommand("dbo.sp_UpdateManagedUser", conn);
            cmd.CommandType = CommandType.StoredProcedure;
            cmd.Parameters.Add("@UserID", SqlDbType.Int).Value = userId;
            cmd.Parameters.Add("@FullName", SqlDbType.NVarChar, 100).Value = fullName.Trim();
            cmd.Parameters.Add("@Phone", SqlDbType.NVarChar, 20).Value = phone.Trim();
            cmd.Parameters.Add("@CityArea", SqlDbType.NVarChar, 100).Value = cityArea.Trim();
            ExecuteNonQuery(cmd);
        }

        public void SetManagedUserActive(int userId, bool isActive, int adminId)
        {
            using SqlConnection conn = OpenConn();
            using SqlCommand cmd = new SqlCommand("dbo.sp_SetManagedUserActive", conn);
            cmd.CommandType = CommandType.StoredProcedure;
            cmd.Parameters.Add("@UserID", SqlDbType.Int).Value = userId;
            cmd.Parameters.Add("@IsActive", SqlDbType.Bit).Value = isActive;
            cmd.Parameters.Add("@AdminUserID", SqlDbType.Int).Value = adminId;
            ExecuteNonQuery(cmd);
        }

        public DataTable GetManagedAnnouncements()
        {
            using SqlConnection conn = OpenConn();
            string sql = @"SELECT a.AnnouncementID, a.Title, a.MessageText, a.Audience,
                                  a.CreatedAt, a.IsActive, u.FullName AS AdminName
                           FROM dbo.Announcements a
                           JOIN dbo.Users u ON a.CreatedBy = u.UserID
                           ORDER BY a.CreatedAt DESC;";
            using SqlDataAdapter da = new SqlDataAdapter(sql, conn);
            DataTable dt = new DataTable();
            Fill(da, dt);
            return dt;
        }

        public DataRow? GetManagedAnnouncement(int announcementId)
        {
            using SqlConnection conn = OpenConn();
            string sql = @"SELECT AnnouncementID, Title, MessageText, Audience
                           FROM dbo.Announcements WHERE AnnouncementID = @AnnouncementID;";
            using SqlCommand cmd = new SqlCommand(sql, conn);
            cmd.Parameters.Add("@AnnouncementID", SqlDbType.Int).Value = announcementId;
            using SqlDataAdapter da = new SqlDataAdapter(cmd);
            DataTable dt = new DataTable();
            Fill(da, dt);
            return dt.Rows.Count == 0 ? null : dt.Rows[0];
        }

        public void UpdateAnnouncement(int announcementId, string title, string messageText, string audience)
        {
            using SqlConnection conn = OpenConn();
            using SqlCommand cmd = new SqlCommand("dbo.sp_UpdateAnnouncement", conn);
            cmd.CommandType = CommandType.StoredProcedure;
            cmd.Parameters.Add("@AnnouncementID", SqlDbType.Int).Value = announcementId;
            cmd.Parameters.Add("@Title", SqlDbType.NVarChar, 100).Value = title.Trim();
            cmd.Parameters.Add("@MessageText", SqlDbType.NVarChar, 1000).Value = messageText.Trim();
            cmd.Parameters.Add("@Audience", SqlDbType.NVarChar, 20).Value = audience;
            ExecuteNonQuery(cmd);
        }

        public void DeleteAnnouncement(int announcementId)
        {
            using SqlConnection conn = OpenConn();
            using SqlCommand cmd = new SqlCommand("dbo.sp_DeleteAnnouncement", conn);
            cmd.CommandType = CommandType.StoredProcedure;
            cmd.Parameters.Add("@AnnouncementID", SqlDbType.Int).Value = announcementId;
            ExecuteNonQuery(cmd);
        }

        public void SetAnnouncementActive(int announcementId, bool isActive)
        {
            using SqlConnection conn = OpenConn();
            using SqlCommand cmd = new SqlCommand("dbo.sp_SetAnnouncementActive", conn);
            cmd.CommandType = CommandType.StoredProcedure;
            cmd.Parameters.Add("@AnnouncementID", SqlDbType.Int).Value = announcementId;
            cmd.Parameters.Add("@IsActive", SqlDbType.Bit).Value = isActive;
            ExecuteNonQuery(cmd);
        }
    }
}