# MandiDirect — Farm to Node Supply Chain System

**Course:** Object-Oriented Programming & Database Systems (2nd Semester Project)  
**Institution:** Department of Data Science, UET Lahore  
**Tech Stack:** C# (ASP.NET Core MVC), ADO.NET (`Microsoft.Data.SqlClient`), Microsoft SQL Server

---

## Group Members

| Sr. # | Name | Registration No. |
| :--- | :--- | :--- |
| 1 | Muhammad Ali | 2026(S)-DS-26 |
| 2 | Hamza Ahmad | 2026(S)-DS-54 |
| 3 | Sharjeel Ahmad | 2026(S)-DS-07 |
| 4 | Taha Bin Ali | 2026(S)-DS-28 |

---

## Project Overview

**MandiDirect** is a blind farm-to-node agricultural supply chain web application that connects farmers (**Zameendars**) directly with urban pickup hubs (**City Nodes**) while keeping farmer identities hidden from retail customers.

### Key Features
* **Role-Based Authentication:** Login, self-registration (`Customer` & `Zameendar`) with one normalized email per account and pickup-hub selection, plus email OTP password recovery.
* **Blind Supply Chain:** Farmers submit harvest batches to city pickup hubs (`NodeManager` verifies and approves batches into live inventory) without exposing supplier identity to buyers. Farmers can remove their own pending batches before review.
* **Farmer Produce Requests:** Farmers submit produce details, image URLs, and suggested prices for Admin approval. Each farmer can have up to five pending requests and can cancel a pending request to free a slot.
* **Customer Storefront & Digital Receipts:** Customers browse node-specific produce with live stock and receive a unique 6-character pickup receipt code. The customer dashboard highlights the latest order; support-message and notification counts are shown separately. Card and wallet payments are simulated for this project; no real money is processed.
* **Order Status:** Orders are `ReadyForPickup` after checkout, `Completed` after a Node Manager verifies pickup, and `Cancelled` if cancelled before pickup. Cancelled orders remain in history and return stock to inventory.
* **Node Pickup Verification:** Node Managers verify customer receipt codes at pickup counters to prevent duplicate redemptions.
* **City Hubs:** Lahore pickup hubs display opening hours (7:00 AM–3:00 PM, whole week).
* **Targeted Announcements & Support Chat:** Admins publish announcements for Farmers, Customers, or Everyone; message history is grouped by conversation. Low-stock alerts are shown in a separate notification section.
* **Admin KPIs & Orders:** Real-time revenue, farm payout, net profit, order statuses, pending produce approvals, open low-stock alerts, and hub sales/profit (`vw_KPI_Profit`, `vw_KPI_NodeSales`), plus order review and cancellation.

---

## Database & OOP Architecture

* **3NF Relational Schema (18 Tables):** `Users`, `FarmerDetails`, `Categories`, `Produce`, `ProducePrices`, `CityNodes`, `SupplyBatches`, `NodeInventory`, `Orders`, `OrderItems` (Junction Table), `Payments`, `Deliveries`, `InventoryAlerts`, `SupportMessages`, `ProductRequests`, `Announcements`, `AnnouncementReads` (per-user announcement read state), and `PasswordResetCodes` (hashed email OTPs).
* **Triggers:** `trg_DeductStock` (auto-deducts node stock on order) and `trg_LowStockAlert` (logs alerts when stock is 15 Kg or less after an order).
* **Stored Procedures:** `sp_RegisterUser`, `sp_PlaceOrder` (transactional order + payment + receipt generation), `sp_ApproveBatch`, `sp_VerifyReceipt`, `sp_CreatePasswordResetCode`, and `sp_VerifyPasswordReset`.
* **Email OOP Classes:** `IEmailSender` is implemented by `SmtpEmailSender` for Gmail SMTP and `FakeEmailSender` for offline demos.
* **Password Reset Rules:** Codes expire in 10 minutes, stop working after 5 incorrect attempts, and no more than 3 codes can be requested in one hour for an account.
* **OOP Concepts:** Inheritance (`User` base class extended by `Admin`, `Zameendar`, `NodeManager`, `Customer`), Polymorphism (`GetHomePage()`, `IPayment` interface, overloaded `SearchProduce`), and encapsulated database access through `DbHelper`.

---

## How to Run Locally

1. For a new database, open **SQL Server Management Studio (SSMS)** and execute `Database/Mandi direct db.sql` first. It creates `MandiDirectDB` with tables, triggers, procedures, views, and seed data. **Warning: this script drops and recreates `MandiDirectDB`, so it deletes the existing database and its data. Do not run it on a database you need to keep.**
2. Execute `Database/Feature updates.sql` after the base script. It adds farmer produce requests, targeted announcements and per-user announcement read tracking, login-lockout columns, the password-hash column size, hub hours, additional Lahore hubs, the cancelled order status, case-insensitive duplicate-email prevention, admin management status fields and procedures, and procedures for batch submissions, produce requests, announcements, and profile updates. It also adds rerunnable demo orders, pending produce requests, announcements, and stock examples without changing the existing demo accounts. For an existing database, skip step 1 and run this update script.
3. Execute `Database/PasswordResetFeature.sql` after Feature updates to add the `PasswordResetCodes` table and the two OTP procedures. It preserves existing data and can be rerun.
4. Update `DefaultConnection` in `appsettings.json` with your local SQL Server instance name.
5. Email is set to Fake mode by default. In Fake mode, the app creates a `FakeInbox` folder in the project directory and writes each demo email there. For real email in local development, store the Gmail settings in User Secrets:
   ```bash
   dotnet user-secrets set "Email:EmailMode" "Real"
   dotnet user-secrets set "Email:SenderAddress" "<gmail address>"
   dotnet user-secrets set "Email:AppPassword" "<app password>"
   ```
   Never put the app password in `appsettings.json`.
6. The HTTP launch profile uses port `5196`; after starting the app, open `http://localhost:5196`.
7. Passwords are stored as ASP.NET Identity password hashes. The demo seed accounts are created with a `PasswordHasher` hash for their initial password `1234`; registration and password reset use the same ASP.NET hasher.
8. The seed script creates these demo accounts. Each starts with password `1234`, stored as a password hash.

| Role | Email | Initial password |
| :--- | :--- | :--- |
| Admin | `admin@mandi.com` | `1234` |
| Zameendar | `farmer@mandi.com` | `1234` |
| Node Manager (Model Town Hub) | `manager@mandi.com` | `1234` |
| Node Manager (Johar Town Hub) | `manager2@mandi.com` | `1234` |
| Node Manager (Faisal Town Hub) | `manager3@mandi.com` | `1234` |
| Customer | `ali@mandi.com` | `1234` |

9. Offline hub map images are stored under `wwwroot/images/hub-maps/` using lowercase area names with hyphens (for example, `model-town-hub.png`). The “Open in Google Maps” link is generated from each hub’s city and area and requires internet; no Google Maps API key is used.
10. Open the project folder in **VS Code** and run:
   ```bash
   dotnet restore
   dotnet run
   ```

For a database demonstration, optionally execute `Database/Demo queries.sql` in SSMS after the setup scripts. It shows the stock triggers, procedure validation, transaction rollback, and KPI views; every data-changing example is rolled back.
##End
##
#
