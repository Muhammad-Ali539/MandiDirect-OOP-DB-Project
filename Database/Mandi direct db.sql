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
-- 1. TABLES (3NF Normalized)
-- =============================================

CREATE TABLE Users (
    UserID INT PRIMARY KEY IDENTITY(1,1),
    FullName NVARCHAR(100) NOT NULL,
    Email NVARCHAR(100) NOT NULL UNIQUE,
    Password NVARCHAR(256) NOT NULL,
    Phone NVARCHAR(20) NOT NULL,
    Role NVARCHAR(20) NOT NULL CHECK (Role IN ('Admin', 'Zameendar', 'NodeManager', 'Customer')),
    SecurityQuestion NVARCHAR(150) NOT NULL DEFAULT 'What is your favorite city?',
    SecurityAnswer NVARCHAR(100) NOT NULL DEFAULT 'Lahore',
    CityArea NVARCHAR(100) NOT NULL DEFAULT 'Lahore - Model Town'
);

CREATE TABLE Categories (
    CategoryID INT PRIMARY KEY IDENTITY(1,1),
    CategoryName NVARCHAR(50) NOT NULL UNIQUE
);

CREATE TABLE Produce (
    ProduceID INT PRIMARY KEY IDENTITY(1,1),
    CategoryID INT NOT NULL,
    ProduceName NVARCHAR(80) NOT NULL UNIQUE,
    Unit NVARCHAR(10) NOT NULL DEFAULT 'Kg',
    ImageUrl NVARCHAR(300) NOT NULL,
    Description NVARCHAR(500) NOT NULL DEFAULT '',
    FOREIGN KEY (CategoryID) REFERENCES Categories(CategoryID)
);

CREATE TABLE ProducePrices (
    PriceID INT PRIMARY KEY IDENTITY(1,1),
    ProduceID INT NOT NULL,
    FarmPricePerKg DECIMAL(10, 2) NOT NULL CHECK (FarmPricePerKg > 0),
    RetailPricePerKg DECIMAL(10, 2) NOT NULL,
    IsCurrent BIT NOT NULL DEFAULT 1,
    CHECK (RetailPricePerKg > FarmPricePerKg),
    FOREIGN KEY (ProduceID) REFERENCES Produce(ProduceID)
);

CREATE TABLE CityNodes (
    NodeID INT PRIMARY KEY IDENTITY(1,1),
    CityName NVARCHAR(50) NOT NULL,
    AreaName NVARCHAR(80) NOT NULL,
    ManagerID INT NOT NULL,
    OpenTime TIME NOT NULL DEFAULT '07:00',
    CloseTime TIME NOT NULL DEFAULT '15:00',
    DaysOpen NVARCHAR(50) NOT NULL DEFAULT 'Whole Week',
    FOREIGN KEY (ManagerID) REFERENCES Users(UserID)
);

CREATE TABLE ProductRequests (
    RequestID INT PRIMARY KEY IDENTITY(1,1),
    FarmerID INT NOT NULL,
    ProduceName NVARCHAR(80) NOT NULL,
    CategoryID INT NOT NULL,
    ImageUrl NVARCHAR(300) NOT NULL,
    Description NVARCHAR(500) NOT NULL,
    FarmPricePerKg DECIMAL(10, 2) NOT NULL CHECK (FarmPricePerKg > 0),
    RetailPricePerKg DECIMAL(10, 2) NOT NULL,
    Status NVARCHAR(20) NOT NULL DEFAULT 'Pending' CHECK (Status IN ('Pending', 'Approved', 'Rejected')),
    AdminNote NVARCHAR(300) NULL,
    CreatedAt DATETIME NOT NULL DEFAULT GETDATE(),
    ReviewedBy INT NULL,
    ReviewedAt DATETIME NULL,
    FOREIGN KEY (FarmerID) REFERENCES Users(UserID),
    FOREIGN KEY (CategoryID) REFERENCES Categories(CategoryID),
    FOREIGN KEY (ReviewedBy) REFERENCES Users(UserID),
    CHECK (RetailPricePerKg > FarmPricePerKg)
);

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

CREATE TABLE NodeInventory (
    InventoryID INT PRIMARY KEY IDENTITY(1,1),
    NodeID INT NOT NULL,
    ProduceID INT NOT NULL,
    AvailableKg DECIMAL(10, 2) NOT NULL DEFAULT 0 CHECK (AvailableKg >= 0),
    UNIQUE (NodeID, ProduceID),
    FOREIGN KEY (NodeID) REFERENCES CityNodes(NodeID),
    FOREIGN KEY (ProduceID) REFERENCES Produce(ProduceID)
);

CREATE TABLE Orders (
    OrderID INT PRIMARY KEY IDENTITY(1,1),
    CustomerID INT NOT NULL,
    NodeID INT NOT NULL,
    TotalAmount DECIMAL(10, 2) NOT NULL,
    OrderDate DATETIME NOT NULL DEFAULT GETDATE(),
    FOREIGN KEY (CustomerID) REFERENCES Users(UserID),
    FOREIGN KEY (NodeID) REFERENCES CityNodes(NodeID)
);

CREATE TABLE OrderItems (
    OrderID INT NOT NULL,
    ProduceID INT NOT NULL,
    QuantityKg DECIMAL(10, 2) NOT NULL CHECK (QuantityKg > 0),
    UnitPrice DECIMAL(10, 2) NOT NULL CHECK (UnitPrice > 0),
    PRIMARY KEY (OrderID, ProduceID),
    FOREIGN KEY (OrderID) REFERENCES Orders(OrderID),
    FOREIGN KEY (ProduceID) REFERENCES Produce(ProduceID)
);

CREATE TABLE Payments (
    PaymentID INT PRIMARY KEY IDENTITY(1,1),
    OrderID INT NOT NULL UNIQUE,
    AmountPaid DECIMAL(10, 2) NOT NULL,
    PaymentMethod NVARCHAR(30) NOT NULL,
    PaidAt DATETIME NOT NULL DEFAULT GETDATE(),
    FOREIGN KEY (OrderID) REFERENCES Orders(OrderID)
);

CREATE TABLE Deliveries (
    DeliveryID INT PRIMARY KEY IDENTITY(1,1),
    OrderID INT NOT NULL UNIQUE,
    ReceiptCode NVARCHAR(10) NOT NULL UNIQUE,
    PickupStatus NVARCHAR(20) NOT NULL DEFAULT 'ReadyForPickup' CHECK (PickupStatus IN ('ReadyForPickup', 'Collected', 'Cancelled')),
    CollectedAt DATETIME NULL,
    FOREIGN KEY (OrderID) REFERENCES Orders(OrderID)
);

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

CREATE TABLE Announcements (
    AnnouncementID INT PRIMARY KEY IDENTITY(1,1),
    Title NVARCHAR(100) NOT NULL,
    MessageText NVARCHAR(1000) NOT NULL,
    Audience NVARCHAR(20) NOT NULL DEFAULT 'Everyone',
    CreatedBy INT NOT NULL,
    CreatedAt DATETIME NOT NULL DEFAULT GETDATE(),
    IsActive BIT NOT NULL DEFAULT 1,
    FOREIGN KEY (CreatedBy) REFERENCES Users(UserID),
    CONSTRAINT CK_Announcements_Audience CHECK (Audience IN ('Farmers', 'Customers', 'Everyone'))
);

CREATE TABLE AnnouncementReads (
    UserID INT NOT NULL,
    AnnouncementID INT NOT NULL,
    ReadAt DATETIME NOT NULL DEFAULT GETDATE(),
    PRIMARY KEY (UserID, AnnouncementID),
    FOREIGN KEY (UserID) REFERENCES Users(UserID),
    FOREIGN KEY (AnnouncementID) REFERENCES Announcements(AnnouncementID)
);
GO

-- =============================================
-- 2. TRIGGERS
-- =============================================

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

-- =============================================
-- 3. STORED PROCEDURES
-- =============================================

CREATE PROCEDURE sp_RegisterUser
    @FullName NVARCHAR(100),
    @Email NVARCHAR(100),
    @Password NVARCHAR(256),
    @Phone NVARCHAR(20),
    @Role NVARCHAR(20),
    @SecurityQuestion NVARCHAR(150),
    @SecurityAnswer NVARCHAR(100),
    @CityArea NVARCHAR(100)
AS
BEGIN
    SET @Email = LOWER(LTRIM(RTRIM(@Email)));

    IF EXISTS (SELECT 1 FROM Users WHERE Email = @Email)
    BEGIN
        RAISERROR('An account with this email already exists.', 16, 1);
        RETURN;
    END

    IF @Role NOT IN ('Customer', 'Zameendar')
    BEGIN
        RAISERROR('Self-registration is allowed for Customer or Zameendar only.', 16, 1);
        RETURN;
    END

    INSERT INTO Users (FullName, Email, Password, Phone, Role, SecurityQuestion, SecurityAnswer, CityArea)
    VALUES (@FullName, @Email, @Password, @Phone, @Role, @SecurityQuestion, @SecurityAnswer, @CityArea);
END;
GO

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

CREATE PROCEDURE sp_CancelOrder
    @OrderID INT,
    @CustomerID INT
AS
BEGIN
    DECLARE @NodeID INT, @ProduceID INT, @QuantityKg DECIMAL(10, 2), @Status NVARCHAR(20);

    SELECT @NodeID = o.NodeID, @ProduceID = oi.ProduceID,
           @QuantityKg = oi.QuantityKg, @Status = d.PickupStatus
    FROM Orders o
    JOIN OrderItems oi ON o.OrderID = oi.OrderID
    JOIN Deliveries d ON o.OrderID = d.OrderID
    WHERE o.OrderID = @OrderID AND o.CustomerID = @CustomerID;

    IF @ProduceID IS NULL
    BEGIN
        RAISERROR('Order was not found for this customer.', 16, 1);
        RETURN;
    END

    IF @Status <> 'ReadyForPickup'
    BEGIN
        RAISERROR('This order can no longer be cancelled.', 16, 1);
        RETURN;
    END

    UPDATE NodeInventory
    SET AvailableKg = AvailableKg + @QuantityKg
    WHERE NodeID = @NodeID AND ProduceID = @ProduceID;

    UPDATE Deliveries
    SET PickupStatus = 'Cancelled', CollectedAt = NULL
    WHERE OrderID = @OrderID;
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

    IF @Status = 'Cancelled'
    BEGIN
        RAISERROR('This order was cancelled.', 16, 1);
        RETURN;
    END

    UPDATE Deliveries
    SET PickupStatus = 'Collected', CollectedAt = GETDATE()
    WHERE OrderID = @OrderID;
END;
GO

-- =============================================
-- 4. KPI VIEWS
-- =============================================

CREATE VIEW vw_KPI_Profit AS
SELECT 
    ISNULL(SUM(oi.QuantityKg * oi.UnitPrice), 0) AS TotalRevenue,
    ISNULL(SUM(oi.QuantityKg * pp.FarmPricePerKg), 0) AS TotalFarmCost,
    ISNULL(SUM(oi.QuantityKg * (oi.UnitPrice - pp.FarmPricePerKg)), 0) AS NetProfit
FROM OrderItems oi
JOIN Deliveries d ON d.OrderID = oi.OrderID
JOIN ProducePrices pp ON oi.ProduceID = pp.ProduceID AND pp.IsCurrent = 1
WHERE d.PickupStatus <> 'Cancelled';
GO

CREATE VIEW vw_KPI_NodeSales AS
SELECT 
    cn.NodeID, cn.CityName, cn.AreaName,
    COUNT(CASE WHEN d.PickupStatus <> 'Cancelled' THEN o.OrderID END) AS TotalOrders,
    ISNULL(SUM(CASE WHEN d.PickupStatus <> 'Cancelled' THEN o.TotalAmount ELSE 0 END), 0) AS TotalSales
FROM CityNodes cn
LEFT JOIN Orders o ON cn.NodeID = o.NodeID
LEFT JOIN Deliveries d ON d.OrderID = o.OrderID
GROUP BY cn.NodeID, cn.CityName, cn.AreaName;
GO

-- =============================================
-- 5. SAMPLE DATA
-- =============================================

INSERT INTO Users (FullName, Email, Password, Phone, Role, SecurityQuestion, SecurityAnswer, CityArea) VALUES
('Usman Admin', 'admin@mandi.com', 'AQAAAAIAAYagAAAAEGKXoGhK8nupY1XsBbUOROO72mhOc5jsWxSCQomRwj37vDtaDFxMS8QhUAhL8vm68w==', '03001111111', 'Admin', 'What is your city?', 'Lahore', 'Lahore - Model Town'),
('Tariq Zameendar', 'farmer@mandi.com', 'AQAAAAIAAYagAAAAEGKXoGhK8nupY1XsBbUOROO72mhOc5jsWxSCQomRwj37vDtaDFxMS8QhUAhL8vm68w==', '03002222222', 'Zameendar', 'What is your village?', 'Kasur', 'Kasur / Lahore'),
('Bilal NodeManager', 'manager@mandi.com', 'AQAAAAIAAYagAAAAEGKXoGhK8nupY1XsBbUOROO72mhOc5jsWxSCQomRwj37vDtaDFxMS8QhUAhL8vm68w==', '03003333333', 'NodeManager', 'What is your city?', 'Lahore', 'Lahore - Model Town'),
('Ali Customer', 'ali@mandi.com', 'AQAAAAIAAYagAAAAEGKXoGhK8nupY1XsBbUOROO72mhOc5jsWxSCQomRwj37vDtaDFxMS8QhUAhL8vm68w==', '03004444444', 'Customer', 'What is your favorite fruit?', 'Mango', 'Lahore - Model Town');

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
('Lahore', 'Johar Town Hub', 3),
('Lahore', 'Faisal Town', 3),
('Lahore', 'Wapda Town', 3),
('Lahore', 'Ameer Chowk', 3),
('Lahore', 'UET Station', 3),
('Lahore', 'Valencia Town', 3),
('Lahore', 'Lake City', 3),
('Lahore', 'Akbar Chowk', 3),
('Lahore', 'Ali Town', 3),
('Lahore', 'Railway Station', 3),
('Lahore', 'Anarkali', 3),
('Lahore', 'GPO', 3),
('Lahore', 'Sabza Zar', 3);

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