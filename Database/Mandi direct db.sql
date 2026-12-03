USE master;
GO

IF DB_ID('MandiDirectDB') IS NOT NULL
BEGIN
    ALTER DATABASE MandiDirectDB SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
    DROP DATABASE MandiDirectDB;
END
GO

CREATE DATABASE MandiDirectDB;
GO

USE MandiDirectDB;
GO

-- =============================================
-- 1. TABLES (3NF Normalized - 11 Tables)
-- =============================================

-- Users (4 roles: Admin, Zameendar, NodeManager, Customer)
CREATE TABLE Users (
    UserID INT PRIMARY KEY IDENTITY(1,1),
    FullName NVARCHAR(100) NOT NULL,
    Email NVARCHAR(100) NOT NULL UNIQUE,
    Password NVARCHAR(100) NOT NULL,
    Phone NVARCHAR(20) NOT NULL,
    Role NVARCHAR(20) NOT NULL CHECK (Role IN ('Admin', 'Zameendar', 'NodeManager', 'Customer'))
);

-- Categories (Leafy Veg, Root Veg, Seasonal Fruit, etc.)
CREATE TABLE Categories (
    CategoryID INT PRIMARY KEY IDENTITY(1,1),
    CategoryName NVARCHAR(50) NOT NULL UNIQUE
);

-- Produce (Vegetables & Fruits linked to Category)
CREATE TABLE Produce (
    ProduceID INT PRIMARY KEY IDENTITY(1,1),
    CategoryID INT NOT NULL,
    ProduceName NVARCHAR(80) NOT NULL UNIQUE,
    Unit NVARCHAR(10) NOT NULL DEFAULT 'Kg',
    FOREIGN KEY (CategoryID) REFERENCES Categories(CategoryID)
);

-- ProducePrices (Dedicated price table for Farm vs Retail rates)
CREATE TABLE ProducePrices (
    PriceID INT PRIMARY KEY IDENTITY(1,1),
    ProduceID INT NOT NULL,
    FarmPricePerKg DECIMAL(10, 2) NOT NULL CHECK (FarmPricePerKg > 0),
    RetailPricePerKg DECIMAL(10, 2) NOT NULL,
    IsCurrent BIT NOT NULL DEFAULT 1,
    CHECK (RetailPricePerKg > FarmPricePerKg),
    FOREIGN KEY (ProduceID) REFERENCES Produce(ProduceID)
);

-- CityNodes (Pickup hubs in cities managed by a NodeManager)
CREATE TABLE CityNodes (
    NodeID INT PRIMARY KEY IDENTITY(1,1),
    CityName NVARCHAR(50) NOT NULL,
    AreaName NVARCHAR(80) NOT NULL,
    ManagerID INT NOT NULL,
    FOREIGN KEY (ManagerID) REFERENCES Users(UserID)
);

-- SupplyBatches (Zameendar sends harvest to CityNode - hidden from Customer)
CREATE TABLE SupplyBatches (
    BatchID INT PRIMARY KEY IDENTITY(1,1),
    ZameendarID INT NOT NULL,
    NodeID INT NOT NULL,
    ProduceID INT NOT NULL,
    SuppliedKg DECIMAL(10, 2) NOT NULL CHECK (SuppliedKg > 0),
    HarvestDate DATE NOT NULL,
    ExpiryDate DATE NOT NULL,
    Status NVARCHAR(20) NOT NULL DEFAULT 'Pending' CHECK (Status IN ('Pending', 'Received', 'Expired')),
    FOREIGN KEY (ZameendarID) REFERENCES Users(UserID),
    FOREIGN KEY (NodeID) REFERENCES CityNodes(NodeID),
    FOREIGN KEY (ProduceID) REFERENCES Produce(ProduceID)
);

-- NodeInventory (Available stock at each CityNode)
CREATE TABLE NodeInventory (
    InventoryID INT PRIMARY KEY IDENTITY(1,1),
    NodeID INT NOT NULL,
    ProduceID INT NOT NULL,
    AvailableKg DECIMAL(10, 2) NOT NULL DEFAULT 0 CHECK (AvailableKg >= 0),
    UNIQUE (NodeID, ProduceID),
    FOREIGN KEY (NodeID) REFERENCES CityNodes(NodeID),
    FOREIGN KEY (ProduceID) REFERENCES Produce(ProduceID)
);

-- Orders (Customer Order Header)
CREATE TABLE Orders (
    OrderID INT PRIMARY KEY IDENTITY(1,1),
    CustomerID INT NOT NULL,
    NodeID INT NOT NULL,
    TotalAmount DECIMAL(10, 2) NOT NULL,
    OrderDate DATETIME NOT NULL DEFAULT GETDATE(),
    FOREIGN KEY (CustomerID) REFERENCES Users(UserID),
    FOREIGN KEY (NodeID) REFERENCES CityNodes(NodeID)
);

-- OrderItems (Junction Table: Many-to-Many between Orders & Produce + locked UnitPrice)
CREATE TABLE OrderItems (
    OrderID INT NOT NULL,
    ProduceID INT NOT NULL,
    QuantityKg DECIMAL(10, 2) NOT NULL CHECK (QuantityKg > 0),
    UnitPrice DECIMAL(10, 2) NOT NULL CHECK (UnitPrice > 0),
    PRIMARY KEY (OrderID, ProduceID),
    FOREIGN KEY (OrderID) REFERENCES Orders(OrderID),
    FOREIGN KEY (ProduceID) REFERENCES Produce(ProduceID)
);

-- Payments (Separate table for Online Payment details)
CREATE TABLE Payments (
    PaymentID INT PRIMARY KEY IDENTITY(1,1),
    OrderID INT NOT NULL UNIQUE,
    AmountPaid DECIMAL(10, 2) NOT NULL,
    PaymentMethod NVARCHAR(30) NOT NULL,
    PaidAt DATETIME NOT NULL DEFAULT GETDATE(),
    FOREIGN KEY (OrderID) REFERENCES Orders(OrderID)
);

-- Deliveries (Separate table for Node Pickup & Receipt Code)
CREATE TABLE Deliveries (
    DeliveryID INT PRIMARY KEY IDENTITY(1,1),
    OrderID INT NOT NULL UNIQUE,
    ReceiptCode NVARCHAR(10) NOT NULL UNIQUE,
    PickupStatus NVARCHAR(20) NOT NULL DEFAULT 'ReadyForPickup' CHECK (PickupStatus IN ('ReadyForPickup', 'Collected')),
    CollectedAt DATETIME NULL,
    FOREIGN KEY (OrderID) REFERENCES Orders(OrderID)
);

-- InventoryAlerts (Filled automatically by Trigger when stock < 15 kg)
CREATE TABLE InventoryAlerts (
    AlertID INT PRIMARY KEY IDENTITY(1,1),
    NodeID INT NOT NULL,
    ProduceID INT NOT NULL,
    Message NVARCHAR(200) NOT NULL,
    CreatedAt DATETIME NOT NULL DEFAULT GETDATE(),
    FOREIGN KEY (NodeID) REFERENCES CityNodes(NodeID),
    FOREIGN KEY (ProduceID) REFERENCES Produce(ProduceID)
);
GO

-- =============================================
-- 2. TRIGGERS
-- =============================================

-- Trigger 1: Deduct stock from NodeInventory when an OrderItem is inserted
CREATE TRIGGER trg_DeductStock
ON OrderItems
AFTER INSERT
AS
BEGIN
    UPDATE ni
    SET ni.AvailableKg = ni.AvailableKg - i.QuantityKg
    FROM NodeInventory ni
    JOIN Orders o ON ni.NodeID = o.NodeID
    JOIN inserted i ON i.OrderID = o.OrderID AND ni.ProduceID = i.ProduceID;
END;
GO

-- Trigger 2: Insert alert if NodeInventory drops below 15 Kg
CREATE TRIGGER trg_LowStockAlert
ON NodeInventory
AFTER UPDATE
AS
BEGIN
    INSERT INTO InventoryAlerts (NodeID, ProduceID, Message)
    SELECT i.NodeID, i.ProduceID,
           'Low stock alert: ' + CAST(i.AvailableKg AS VARCHAR(20)) + ' Kg left'
    FROM inserted i
    JOIN deleted d ON i.InventoryID = d.InventoryID
    WHERE i.AvailableKg < 15 AND d.AvailableKg >= 15;
END;
GO

-- =============================================
-- 3. STORED PROCEDURES
-- =============================================

-- Procedure 1: Place Customer Order + Payment + Delivery Receipt in 1 Transaction
CREATE PROCEDURE sp_PlaceOrder
    @CustomerID INT,
    @NodeID INT,
    @ProduceID INT,
    @QuantityKg DECIMAL(10, 2),
    @PaymentMethod NVARCHAR(30),
    @GeneratedCode NVARCHAR(10) OUTPUT
AS
BEGIN
    BEGIN TRY
        BEGIN TRANSACTION;

        DECLARE @Stock DECIMAL(10, 2);
        DECLARE @Price DECIMAL(10, 2);
        DECLARE @Total DECIMAL(10, 2);
        DECLARE @NewOrderID INT;

        SELECT @Stock = AvailableKg FROM NodeInventory
        WHERE NodeID = @NodeID AND ProduceID = @ProduceID;

        IF @Stock IS NULL OR @Stock < @QuantityKg
        BEGIN
            RAISERROR('Not enough stock available at this city node.', 16, 1);
        END

        SELECT @Price = RetailPricePerKg FROM ProducePrices
        WHERE ProduceID = @ProduceID AND IsCurrent = 1;

        SET @Total = @Price * @QuantityKg;
        SET @GeneratedCode = UPPER(LEFT(REPLACE(CAST(NEWID() AS VARCHAR(36)), '-', ''), 6));

        INSERT INTO Orders (CustomerID, NodeID, TotalAmount)
        VALUES (@CustomerID, @NodeID, @Total);
        SET @NewOrderID = SCOPE_IDENTITY();

        INSERT INTO OrderItems (OrderID, ProduceID, QuantityKg, UnitPrice)
        VALUES (@NewOrderID, @ProduceID, @QuantityKg, @Price);

        INSERT INTO Payments (OrderID, AmountPaid, PaymentMethod)
        VALUES (@NewOrderID, @Total, @PaymentMethod);

        INSERT INTO Deliveries (OrderID, ReceiptCode, PickupStatus)
        VALUES (@NewOrderID, @GeneratedCode, 'ReadyForPickup');

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END;
GO

-- Procedure 2: Node Manager approves Zameendar batch and adds stock
CREATE PROCEDURE sp_ApproveBatch
    @BatchID INT
AS
BEGIN
    DECLARE @NodeID INT, @ProduceID INT, @Kg DECIMAL(10, 2), @Status NVARCHAR(20);

    SELECT @NodeID = NodeID, @ProduceID = ProduceID, @Kg = SuppliedKg, @Status = Status
    FROM SupplyBatches WHERE BatchID = @BatchID;

    IF @Status <> 'Pending'
    BEGIN
        RAISERROR('Batch is already processed.', 16, 1);
        RETURN;
    END

    UPDATE SupplyBatches SET Status = 'Received' WHERE BatchID = @BatchID;

    IF EXISTS (SELECT 1 FROM NodeInventory WHERE NodeID = @NodeID AND ProduceID = @ProduceID)
        UPDATE NodeInventory SET AvailableKg = AvailableKg + @Kg
        WHERE NodeID = @NodeID AND ProduceID = @ProduceID;
    ELSE
        INSERT INTO NodeInventory (NodeID, ProduceID, AvailableKg)
        VALUES (@NodeID, @ProduceID, @Kg);
END;
GO

-- Procedure 3: Node Manager verifies receipt code and marks order Collected
CREATE PROCEDURE sp_VerifyReceipt
    @ReceiptCode NVARCHAR(10),
    @NodeID INT
AS
BEGIN
    DECLARE @OrderID INT, @Status NVARCHAR(20);

    SELECT @OrderID = d.OrderID, @Status = d.PickupStatus
    FROM Deliveries d
    JOIN Orders o ON d.OrderID = o.OrderID
    WHERE d.ReceiptCode = @ReceiptCode AND o.NodeID = @NodeID;

    IF @OrderID IS NULL
    BEGIN
        RAISERROR('Invalid receipt code for this city node.', 16, 1);
        RETURN;
    END

    IF @Status = 'Collected'
    BEGIN
        RAISERROR('This order has already been collected.', 16, 1);
        RETURN;
    END

    UPDATE Deliveries
    SET PickupStatus = 'Collected', CollectedAt = GETDATE()
    WHERE OrderID = @OrderID;
END;
GO

-- =============================================
-- 4. KPI VIEWS (For Admin Dashboard)
-- =============================================

-- KPI 1: Total Revenue, Farm Cost & Net Profit
CREATE VIEW vw_KPI_Profit AS
SELECT 
    ISNULL(SUM(oi.QuantityKg * oi.UnitPrice), 0) AS TotalRevenue,
    ISNULL(SUM(oi.QuantityKg * pp.FarmPricePerKg), 0) AS TotalFarmCost,
    ISNULL(SUM(oi.QuantityKg * (oi.UnitPrice - pp.FarmPricePerKg)), 0) AS NetProfit
FROM OrderItems oi
JOIN ProducePrices pp ON oi.ProduceID = pp.ProduceID AND pp.IsCurrent = 1;
GO

-- KPI 2: Sales & Orders per City Node
CREATE VIEW vw_KPI_NodeSales AS
SELECT 
    cn.NodeID,
    cn.CityName,
    cn.AreaName,
    COUNT(o.OrderID) AS TotalOrders,
    ISNULL(SUM(o.TotalAmount), 0) AS TotalSales
FROM CityNodes cn
LEFT JOIN Orders o ON cn.NodeID = o.NodeID
GROUP BY cn.NodeID, cn.CityName, cn.AreaName;
GO

-- =============================================
-- 5. SAMPLE DATA (Ready to Test)
-- =============================================

INSERT INTO Users (FullName, Email, Password, Phone, Role) VALUES
('Admin User', 'admin@mandi.com', '1234', '03001111111', 'Admin'),
('Tariq Zameendar', 'farmer@mandi.com', '1234', '03002222222', 'Zameendar'),
('Bilal Manager', 'manager@mandi.com', '1234', '03003333333', 'NodeManager'),
('Ali Customer', 'ali@mandi.com', '1234', '03004444444', 'Customer');

INSERT INTO Categories (CategoryName) VALUES
('Root Vegetables'),
('Leafy Vegetables'),
('Seasonal Fruits');

INSERT INTO Produce (CategoryID, ProduceName, Unit) VALUES
(1, 'Potato', 'Kg'),
(2, 'Spinach', 'Kg'),
(3, 'Kinnow', 'Kg');

INSERT INTO ProducePrices (ProduceID, FarmPricePerKg, RetailPricePerKg, IsCurrent) VALUES
(1, 50.00, 80.00, 1),
(2, 30.00, 50.00, 1),
(3, 100.00, 150.00, 1);

INSERT INTO CityNodes (CityName, AreaName, ManagerID) VALUES
('Lahore', 'Model Town', 3),
('Lahore', 'Johar Town', 3);

INSERT INTO NodeInventory (NodeID, ProduceID, AvailableKg) VALUES
(1, 1, 100.00),
(1, 2, 20.00),
(1, 3, 80.00),
(2, 1, 60.00);
GO

USE master;
GO

IF DB_ID('MandiDirectDB') IS NOT NULL
BEGIN
    ALTER DATABASE MandiDirectDB SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
    DROP DATABASE MandiDirectDB;
END
GO

CREATE DATABASE MandiDirectDB;
GO

USE MandiDirectDB;
GO

-- 1. Users (with Security Question for Forgot Password)
CREATE TABLE Users (
    UserID INT PRIMARY KEY IDENTITY(1,1),
    FullName NVARCHAR(100) NOT NULL,
    Email NVARCHAR(100) NOT NULL UNIQUE,
    Password NVARCHAR(100) NOT NULL,
    Phone NVARCHAR(20) NOT NULL,
    Role NVARCHAR(20) NOT NULL CHECK (Role IN ('Admin', 'Zameendar', 'NodeManager', 'Customer')),
    SecurityQuestion NVARCHAR(150) NOT NULL DEFAULT 'What is your favorite city?',
    SecurityAnswer NVARCHAR(100) NOT NULL DEFAULT 'Lahore'
);

-- 2. Categories
CREATE TABLE Categories (
    CategoryID INT PRIMARY KEY IDENTITY(1,1),
    CategoryName NVARCHAR(50) NOT NULL UNIQUE
);

-- 3. Produce (with ImageUrl for vegetable cards)
CREATE TABLE Produce (
    ProduceID INT PRIMARY KEY IDENTITY(1,1),
    CategoryID INT NOT NULL,
    ProduceName NVARCHAR(80) NOT NULL UNIQUE,
    Unit NVARCHAR(10) NOT NULL DEFAULT 'Kg',
    ImageUrl NVARCHAR(300) NOT NULL,
    FOREIGN KEY (CategoryID) REFERENCES Categories(CategoryID)
);

-- 4. ProducePrices
CREATE TABLE ProducePrices (
    PriceID INT PRIMARY KEY IDENTITY(1,1),
    ProduceID INT NOT NULL,
    FarmPricePerKg DECIMAL(10, 2) NOT NULL CHECK (FarmPricePerKg > 0),
    RetailPricePerKg DECIMAL(10, 2) NOT NULL,
    IsCurrent BIT NOT NULL DEFAULT 1,
    CHECK (RetailPricePerKg > FarmPricePerKg),
    FOREIGN KEY (ProduceID) REFERENCES Produce(ProduceID)
);

-- 5. CityNodes
CREATE TABLE CityNodes (
    NodeID INT PRIMARY KEY IDENTITY(1,1),
    CityName NVARCHAR(50) NOT NULL,
    AreaName NVARCHAR(80) NOT NULL,
    ManagerID INT NOT NULL,
    FOREIGN KEY (ManagerID) REFERENCES Users(UserID)
);

-- 6. SupplyBatches
CREATE TABLE SupplyBatches (
    BatchID INT PRIMARY KEY IDENTITY(1,1),
    ZameendarID INT NOT NULL,
    NodeID INT NOT NULL,
    ProduceID INT NOT NULL,
    SuppliedKg DECIMAL(10, 2) NOT NULL CHECK (SuppliedKg > 0),
    HarvestDate DATE NOT NULL,
    ExpiryDate DATE NOT NULL,
    Status NVARCHAR(20) NOT NULL DEFAULT 'Pending' CHECK (Status IN ('Pending', 'Received', 'Expired')),
    FOREIGN KEY (ZameendarID) REFERENCES Users(UserID),
    FOREIGN KEY (NodeID) REFERENCES CityNodes(NodeID),
    FOREIGN KEY (ProduceID) REFERENCES Produce(ProduceID)
);

-- 7. NodeInventory
CREATE TABLE NodeInventory (
    InventoryID INT PRIMARY KEY IDENTITY(1,1),
    NodeID INT NOT NULL,
    ProduceID INT NOT NULL,
    AvailableKg DECIMAL(10, 2) NOT NULL DEFAULT 0 CHECK (AvailableKg >= 0),
    UNIQUE (NodeID, ProduceID),
    FOREIGN KEY (NodeID) REFERENCES CityNodes(NodeID),
    FOREIGN KEY (ProduceID) REFERENCES Produce(ProduceID)
);

-- 8. Orders
CREATE TABLE Orders (
    OrderID INT PRIMARY KEY IDENTITY(1,1),
    CustomerID INT NOT NULL,
    NodeID INT NOT NULL,
    TotalAmount DECIMAL(10, 2) NOT NULL,
    OrderDate DATETIME NOT NULL DEFAULT GETDATE(),
    FOREIGN KEY (CustomerID) REFERENCES Users(UserID),
    FOREIGN KEY (NodeID) REFERENCES CityNodes(NodeID)
);

-- 9. OrderItems (Junction Table)
CREATE TABLE OrderItems (
    OrderID INT NOT NULL,
    ProduceID INT NOT NULL,
    QuantityKg DECIMAL(10, 2) NOT NULL CHECK (QuantityKg > 0),
    UnitPrice DECIMAL(10, 2) NOT NULL CHECK (UnitPrice > 0),
    PRIMARY KEY (OrderID, ProduceID),
    FOREIGN KEY (OrderID) REFERENCES Orders(OrderID),
    FOREIGN KEY (ProduceID) REFERENCES Produce(ProduceID)
);

-- 10. Payments
CREATE TABLE Payments (
    PaymentID INT PRIMARY KEY IDENTITY(1,1),
    OrderID INT NOT NULL UNIQUE,
    AmountPaid DECIMAL(10, 2) NOT NULL,
    PaymentMethod NVARCHAR(30) NOT NULL,
    PaidAt DATETIME NOT NULL DEFAULT GETDATE(),
    FOREIGN KEY (OrderID) REFERENCES Orders(OrderID)
);

-- 11. Deliveries
CREATE TABLE Deliveries (
    DeliveryID INT PRIMARY KEY IDENTITY(1,1),
    OrderID INT NOT NULL UNIQUE,
    ReceiptCode NVARCHAR(10) NOT NULL UNIQUE,
    PickupStatus NVARCHAR(20) NOT NULL DEFAULT 'ReadyForPickup' CHECK (PickupStatus IN ('ReadyForPickup', 'Collected')),
    CollectedAt DATETIME NULL,
    FOREIGN KEY (OrderID) REFERENCES Orders(OrderID)
);

-- 12. InventoryAlerts (Notifications)
CREATE TABLE InventoryAlerts (
    AlertID INT PRIMARY KEY IDENTITY(1,1),
    NodeID INT NOT NULL,
    ProduceID INT NOT NULL,
    Message NVARCHAR(200) NOT NULL,
    IsRead BIT NOT NULL DEFAULT 0,
    CreatedAt DATETIME NOT NULL DEFAULT GETDATE(),
    FOREIGN KEY (NodeID) REFERENCES CityNodes(NodeID),
    FOREIGN KEY (ProduceID) REFERENCES Produce(ProduceID)
);

-- 13. SupportMessages (Text Query Menu between Users & Admin)
CREATE TABLE SupportMessages (
    MessageID INT PRIMARY KEY IDENTITY(1,1),
    SenderID INT NOT NULL,
    ReceiverID INT NOT NULL,
    Subject NVARCHAR(100) NOT NULL,
    MessageText NVARCHAR(500) NOT NULL,
    IsRead BIT NOT NULL DEFAULT 0,
    SentAt DATETIME NOT NULL DEFAULT GETDATE(),
    FOREIGN KEY (SenderID) REFERENCES Users(UserID),
    FOREIGN KEY (ReceiverID) REFERENCES Users(UserID)
);
GO

-- TRIGGERS
CREATE TRIGGER trg_DeductStock
ON OrderItems
AFTER INSERT
AS
BEGIN
    UPDATE ni
    SET ni.AvailableKg = ni.AvailableKg - i.QuantityKg
    FROM NodeInventory ni
    JOIN Orders o ON ni.NodeID = o.NodeID
    JOIN inserted i ON i.OrderID = o.OrderID AND ni.ProduceID = i.ProduceID;
END;
GO

CREATE TRIGGER trg_LowStockAlert
ON NodeInventory
AFTER UPDATE
AS
BEGIN
    INSERT INTO InventoryAlerts (NodeID, ProduceID, Message)
    SELECT i.NodeID, i.ProduceID,
           'Low stock at Node #' + CAST(i.NodeID AS VARCHAR(10)) + ': ' + CAST(i.AvailableKg AS VARCHAR(20)) + ' Kg remaining'
    FROM inserted i
    JOIN deleted d ON i.InventoryID = d.InventoryID
    WHERE i.AvailableKg < 15 AND d.AvailableKg >= 15;
END;
GO

-- STORED PROCEDURES
CREATE PROCEDURE sp_PlaceOrder
    @CustomerID INT,
    @NodeID INT,
    @ProduceID INT,
    @QuantityKg DECIMAL(10, 2),
    @PaymentMethod NVARCHAR(30),
    @NewOrderID INT OUTPUT,
    @GeneratedCode NVARCHAR(10) OUTPUT
AS
BEGIN
    BEGIN TRY
        BEGIN TRANSACTION;

        DECLARE @Stock DECIMAL(10, 2);
        DECLARE @Price DECIMAL(10, 2);
        DECLARE @Total DECIMAL(10, 2);

        SELECT @Stock = AvailableKg FROM NodeInventory
        WHERE NodeID = @NodeID AND ProduceID = @ProduceID;

        IF @Stock IS NULL OR @Stock < @QuantityKg
            RAISERROR('Not enough stock available at this city node.', 16, 1);

        SELECT @Price = RetailPricePerKg FROM ProducePrices
        WHERE ProduceID = @ProduceID AND IsCurrent = 1;

        SET @Total = @Price * @QuantityKg;
        SET @GeneratedCode = UPPER(LEFT(REPLACE(CAST(NEWID() AS VARCHAR(36)), '-', ''), 6));

        INSERT INTO Orders (CustomerID, NodeID, TotalAmount)
        VALUES (@CustomerID, @NodeID, @Total);
        SET @NewOrderID = SCOPE_IDENTITY();

        INSERT INTO OrderItems (OrderID, ProduceID, QuantityKg, UnitPrice)
        VALUES (@NewOrderID, @ProduceID, @QuantityKg, @Price);

        INSERT INTO Payments (OrderID, AmountPaid, PaymentMethod)
        VALUES (@NewOrderID, @Total, @PaymentMethod);

        INSERT INTO Deliveries (OrderID, ReceiptCode, PickupStatus)
        VALUES (@NewOrderID, @GeneratedCode, 'ReadyForPickup');

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END;
GO

CREATE PROCEDURE sp_ApproveBatch
    @BatchID INT
AS
BEGIN
    DECLARE @NodeID INT, @ProduceID INT, @Kg DECIMAL(10, 2), @Status NVARCHAR(20);

    SELECT @NodeID = NodeID, @ProduceID = ProduceID, @Kg = SuppliedKg, @Status = Status
    FROM SupplyBatches WHERE BatchID = @BatchID;

    IF @Status <> 'Pending'
    BEGIN
        RAISERROR('Batch already processed.', 16, 1);
        RETURN;
    END

    UPDATE SupplyBatches SET Status = 'Received' WHERE BatchID = @BatchID;

    IF EXISTS (SELECT 1 FROM NodeInventory WHERE NodeID = @NodeID AND ProduceID = @ProduceID)
        UPDATE NodeInventory SET AvailableKg = AvailableKg + @Kg
        WHERE NodeID = @NodeID AND ProduceID = @ProduceID;
    ELSE
        INSERT INTO NodeInventory (NodeID, ProduceID, AvailableKg)
        VALUES (@NodeID, @ProduceID, @Kg);
END;
GO

CREATE PROCEDURE sp_VerifyReceipt
    @ReceiptCode NVARCHAR(10),
    @NodeID INT
AS
BEGIN
    DECLARE @OrderID INT, @Status NVARCHAR(20);

    SELECT @OrderID = d.OrderID, @Status = d.PickupStatus
    FROM Deliveries d
    JOIN Orders o ON d.OrderID = o.OrderID
    WHERE d.ReceiptCode = @ReceiptCode AND o.NodeID = @NodeID;

    IF @OrderID IS NULL
    BEGIN
        RAISERROR('Invalid receipt code for this city node.', 16, 1);
        RETURN;
    END

    IF @Status = 'Collected'
    BEGIN
        RAISERROR('This order has already been collected.', 16, 1);
        RETURN;
    END

    UPDATE Deliveries
    SET PickupStatus = 'Collected', CollectedAt = GETDATE()
    WHERE OrderID = @OrderID;
END;
GO

-- KPI VIEWS
CREATE VIEW vw_KPI_Profit AS
SELECT 
    ISNULL(SUM(oi.QuantityKg * oi.UnitPrice), 0) AS TotalRevenue,
    ISNULL(SUM(oi.QuantityKg * pp.FarmPricePerKg), 0) AS TotalFarmCost,
    ISNULL(SUM(oi.QuantityKg * (oi.UnitPrice - pp.FarmPricePerKg)), 0) AS NetProfit
FROM OrderItems oi
JOIN ProducePrices pp ON oi.ProduceID = pp.ProduceID AND pp.IsCurrent = 1;
GO

CREATE VIEW vw_KPI_NodeSales AS
SELECT 
    cn.NodeID, cn.CityName, cn.AreaName,
    COUNT(o.OrderID) AS TotalOrders,
    ISNULL(SUM(o.TotalAmount), 0) AS TotalSales
FROM CityNodes cn
LEFT JOIN Orders o ON cn.NodeID = o.NodeID
GROUP BY cn.NodeID, cn.CityName, cn.AreaName;
GO

-- SAMPLE DATA (With Vegetable Images & Security Questions)
INSERT INTO Users (FullName, Email, Password, Phone, Role, SecurityQuestion, SecurityAnswer) VALUES
('Usman Admin', 'admin@mandi.com', '1234', '03001111111', 'Admin', 'What is your city?', 'Lahore'),
('Tariq Zameendar', 'farmer@mandi.com', '1234', '03002222222', 'Zameendar', 'What is your village?', 'Kasur'),
('Bilal NodeManager', 'manager@mandi.com', '1234', '03003333333', 'NodeManager', 'What is your city?', 'Lahore'),
('Ali Customer', 'ali@mandi.com', '1234', '03004444444', 'Customer', 'What is your favorite fruit?', 'Mango');

INSERT INTO Categories (CategoryName) VALUES
('Root Vegetables'),
('Leafy Vegetables'),
('Seasonal Fruits');

INSERT INTO Produce (CategoryID, ProduceName, Unit, ImageUrl) VALUES
(1, 'Fresh Potatoes', 'Kg', 'https://images.unsplash.com/photo-1518977676601-b53f82aba655?w=500&q=80'),
(2, 'Organic Spinach', 'Kg', 'https://images.unsplash.com/photo-1576045057995-568f588f82fb?w=500&q=80'),
(3, 'Sargodha Kinnow', 'Kg', 'https://images.unsplash.com/photo-1582979512210-99b6a53386f9?w=500&q=80'),
(1, 'Red Tomatoes', 'Kg', 'https://images.unsplash.com/photo-1592924357228-91a4daadcfea?w=500&q=80'),
(1, 'Red Onions', 'Kg', 'https://images.unsplash.com/photo-1618512496248-a07fe83aa8cb?w=500&q=80'),
(3, 'Fresh Bananas', 'Kg', 'https://images.unsplash.com/photo-1571771894821-ce9b6c11b08e?w=500&q=80');

INSERT INTO ProducePrices (ProduceID, FarmPricePerKg, RetailPricePerKg, IsCurrent) VALUES
(1, 50.00, 80.00, 1),
(2, 30.00, 50.00, 1),
(3, 100.00, 150.00, 1),
(4, 60.00, 95.00, 1),
(5, 70.00, 110.00, 1),
(6, 90.00, 130.00, 1);

INSERT INTO CityNodes (CityName, AreaName, ManagerID) VALUES
('Lahore', 'Model Town Hub', 3),
('Lahore', 'Johar Town Hub', 3);

INSERT INTO NodeInventory (NodeID, ProduceID, AvailableKg) VALUES
(1, 1, 120.00),
(1, 2, 18.00),
(1, 3, 90.00),
(1, 4, 75.00),
(1, 5, 100.00),
(1, 6, 60.00),
(2, 1, 80.00),
(2, 3, 50.00);

INSERT INTO SupportMessages (SenderID, ReceiverID, Subject, MessageText) VALUES
(4, 1, 'Pickup Timing Query', 'Assalam-o-Alaikum Admin, what time does Model Town Hub close?'),
(1, 4, 'Re: Pickup Timing Query', 'Walaikum Assalam Ali! Model Town Hub is open from 8:00 AM to 9:00 PM.');
GO