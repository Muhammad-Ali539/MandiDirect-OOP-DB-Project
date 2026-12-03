# MandiDirect — Blind Farm-to-Node Supply Chain System

**Course:** Object-Oriented Programming & Database Systems (2nd Semester Project)  
**Institution:** Department of Data Science, UET Lahore  
**Tech Stack:** C# (ASP.NET Core MVC), ADO.NET (`Microsoft.Data.SqlClient`), Microsoft SQL Server

---

## Group Members

| Sr. # | Name | Registration No. |
| :--- | :--- | :--- |
| 1 | Muhammad Ali | 2026(S)-DS-26 |
| 2 | Member 2 Name | 2026(S)-DS-XX |
| 3 | Member 3 Name | 2026(S)-DS-XX |
| 4 | Member 4 Name | 2026(S)-DS-XX |

---

## Project Overview

**MandiDirect** is a blind farm-to-node agricultural supply chain web application that connects farmers (**Zameendars**) directly with urban pickup hubs (**City Nodes**) while keeping farmer identities hidden from retail customers.

### Key Features
* **Role-Based Authentication:** Login, self-registration (`Customer` & `Zameendar`), and security-question password recovery.
* **Blind Supply Chain:** Farmers submit harvest batches to city pickup hubs (`NodeManager` verifies and approves batches into live inventory) without exposing supplier identity to buyers.
* **Customer Storefront & Digital Receipts:** Customers browse node-specific produce with live stock, pay online (`Card` or `MobileWallet`), and receive a unique 6-character pickup receipt code.
* **Node Pickup Verification:** Node Managers verify customer receipt codes at pickup counters to prevent duplicate redemptions.
* **Admin KPIs & Support Chat:** Real-time revenue, farm payout, net profit, and city-node sales views (`vw_KPI_Profit`, `vw_KPI_NodeSales`), low-stock notifications, and user-to-admin support messaging.

---

## Database & OOP Architecture

* **3NF Relational Schema (13 Tables):** `Users`, `Categories`, `Produce`, `ProducePrices`, `CityNodes`, `SupplyBatches`, `NodeInventory`, `Orders`, `OrderItems` (Junction Table), `Payments`, `Deliveries`, `InventoryAlerts`, and `SupportMessages`.
* **Triggers:** `trg_DeductStock` (auto-deducts node stock on order) and `trg_LowStockAlert` (logs alerts when stock drops below 15 Kg).
* **Stored Procedures:** `sp_RegisterUser`, `sp_PlaceOrder` (transactional order + payment + receipt generation), `sp_ApproveBatch`, and `sp_VerifyReceipt`.
* **OOP Concepts:** Inheritance (`User` base class extended by `Admin`, `Zameendar`, `NodeManager`, `Customer`), Polymorphism (`GetHomePage()`, `IPayment` interface, overloaded `SearchProduce`), and Encapsulation (`StockItem`).

---

## How to Run Locally

1. Open **SQL Server Management Studio (SSMS)** and execute the database script to create `MandiDirectDB` with tables, triggers, procedures, views, and seed data.
2. Update `DefaultConnection` in `appsettings.json` with your local SQL Server instance name.
3. Open the project folder in **VS Code** and run:
   ```bash
   dotnet restore
   dotnet run