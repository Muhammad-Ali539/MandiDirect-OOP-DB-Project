USE MandiDirectDB;
GO

ALTER TABLE dbo.Users ALTER COLUMN Password NVARCHAR(256) NOT NULL;
GO

IF COL_LENGTH('dbo.Produce', 'Description') IS NULL
    ALTER TABLE dbo.Produce ADD Description NVARCHAR(500) NOT NULL
        CONSTRAINT DF_Produce_Description DEFAULT '' WITH VALUES;
GO

IF COL_LENGTH('dbo.CityNodes', 'OpenTime') IS NULL
    ALTER TABLE dbo.CityNodes ADD OpenTime TIME NOT NULL
        CONSTRAINT DF_CityNodes_OpenTime DEFAULT '07:00' WITH VALUES;
GO

IF COL_LENGTH('dbo.CityNodes', 'CloseTime') IS NULL
    ALTER TABLE dbo.CityNodes ADD CloseTime TIME NOT NULL
        CONSTRAINT DF_CityNodes_CloseTime DEFAULT '15:00' WITH VALUES;
GO

IF COL_LENGTH('dbo.CityNodes', 'DaysOpen') IS NULL
    ALTER TABLE dbo.CityNodes ADD DaysOpen NVARCHAR(50) NOT NULL
        CONSTRAINT DF_CityNodes_DaysOpen DEFAULT 'Whole Week' WITH VALUES;
GO

IF OBJECT_ID('dbo.ProductRequests', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.ProductRequests (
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
        FOREIGN KEY (FarmerID) REFERENCES dbo.Users(UserID),
        FOREIGN KEY (CategoryID) REFERENCES dbo.Categories(CategoryID),
        FOREIGN KEY (ReviewedBy) REFERENCES dbo.Users(UserID),
        CHECK (RetailPricePerKg > FarmPricePerKg)
    );
END;
GO

IF OBJECT_ID('dbo.Announcements', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.Announcements (
        AnnouncementID INT PRIMARY KEY IDENTITY(1,1),
        Title NVARCHAR(100) NOT NULL,
        MessageText NVARCHAR(1000) NOT NULL,
        Audience NVARCHAR(20) NOT NULL DEFAULT 'Everyone',
        CreatedBy INT NOT NULL,
        CreatedAt DATETIME NOT NULL DEFAULT GETDATE(),
        IsActive BIT NOT NULL DEFAULT 1,
        FOREIGN KEY (CreatedBy) REFERENCES dbo.Users(UserID),
        CONSTRAINT CK_Announcements_Audience CHECK (Audience IN ('Farmers', 'Customers', 'Everyone'))
    );
END;
GO

IF COL_LENGTH('dbo.Announcements', 'Audience') IS NULL
    ALTER TABLE dbo.Announcements ADD Audience NVARCHAR(20) NOT NULL
        CONSTRAINT DF_Announcements_Audience DEFAULT 'Everyone' WITH VALUES;
GO

IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = 'CK_Announcements_Audience')
    ALTER TABLE dbo.Announcements
        ADD CONSTRAINT CK_Announcements_Audience
        CHECK (Audience IN ('Farmers', 'Customers', 'Everyone'));
GO

IF OBJECT_ID('dbo.AnnouncementReads', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.AnnouncementReads (
        UserID INT NOT NULL,
        AnnouncementID INT NOT NULL,
        ReadAt DATETIME NOT NULL DEFAULT GETDATE(),
        PRIMARY KEY (UserID, AnnouncementID),
        FOREIGN KEY (UserID) REFERENCES dbo.Users(UserID),
        FOREIGN KEY (AnnouncementID) REFERENCES dbo.Announcements(AnnouncementID)
    );
END;
GO

DECLARE @ManagerID INT;
SELECT TOP 1 @ManagerID = ManagerID FROM dbo.CityNodes ORDER BY NodeID;
IF @ManagerID IS NULL
    SELECT TOP 1 @ManagerID = UserID FROM dbo.Users WHERE Role = 'NodeManager' ORDER BY UserID;
IF @ManagerID IS NULL
BEGIN
    ;THROW 50001, 'Create a NodeManager before adding city nodes.', 1;
END;

DECLARE @NewNodes TABLE (AreaName NVARCHAR(80));
INSERT INTO @NewNodes (AreaName) VALUES
    ('Faisal Town'),
    ('Wapda Town'),
    ('Ameer Chowk'),
    ('UET Station'),
    ('Valencia Town'),
    ('Lake City'),
    ('Akbar Chowk'),
    ('Ali Town'),
    ('Railway Station'),
    ('Anarkali'),
    ('GPO'),
    ('Sabza Zar');

INSERT INTO dbo.CityNodes (CityName, AreaName, ManagerID, OpenTime, CloseTime, DaysOpen)
SELECT 'Lahore', n.AreaName, @ManagerID, '07:00', '15:00', 'Whole Week'
FROM @NewNodes n
WHERE NOT EXISTS (
    SELECT 1 FROM dbo.CityNodes existing
    WHERE existing.CityName = 'Lahore' AND existing.AreaName = n.AreaName
);
GO

IF NOT EXISTS (
    SELECT 1
    FROM sys.check_constraints
    WHERE parent_object_id = OBJECT_ID('dbo.Deliveries')
      AND definition LIKE '%Cancelled%'
)
BEGIN
    DECLARE @PickupStatusConstraint SYSNAME;
    DECLARE @DropConstraintSql NVARCHAR(300);
    SELECT TOP 1 @PickupStatusConstraint = name
    FROM sys.check_constraints
    WHERE parent_object_id = OBJECT_ID('dbo.Deliveries')
      AND definition LIKE '%PickupStatus%';

    IF @PickupStatusConstraint IS NOT NULL
    BEGIN
        SET @DropConstraintSql = N'ALTER TABLE dbo.Deliveries DROP CONSTRAINT ' + QUOTENAME(@PickupStatusConstraint);
        EXEC sys.sp_executesql @DropConstraintSql;
    END;

    ALTER TABLE dbo.Deliveries
        ADD CONSTRAINT CK_Deliveries_PickupStatus
        CHECK (PickupStatus IN ('ReadyForPickup', 'Collected', 'Cancelled'));
END;
GO

ALTER VIEW dbo.vw_KPI_Profit AS
SELECT
    ISNULL(SUM(oi.QuantityKg * oi.UnitPrice), 0) AS TotalRevenue,
    ISNULL(SUM(oi.QuantityKg * pp.FarmPricePerKg), 0) AS TotalFarmCost,
    ISNULL(SUM(oi.QuantityKg * (oi.UnitPrice - pp.FarmPricePerKg)), 0) AS NetProfit
FROM dbo.OrderItems oi
JOIN dbo.Deliveries d ON d.OrderID = oi.OrderID
JOIN dbo.ProducePrices pp ON oi.ProduceID = pp.ProduceID AND pp.IsCurrent = 1
WHERE d.PickupStatus <> 'Cancelled';
GO

ALTER VIEW dbo.vw_KPI_NodeSales AS
SELECT
    cn.NodeID, cn.CityName, cn.AreaName,
    COUNT(CASE WHEN d.PickupStatus <> 'Cancelled' THEN o.OrderID END) AS TotalOrders,
    ISNULL(SUM(CASE WHEN d.PickupStatus <> 'Cancelled' THEN o.TotalAmount ELSE 0 END), 0) AS TotalSales
FROM dbo.CityNodes cn
LEFT JOIN dbo.Orders o ON cn.NodeID = o.NodeID
LEFT JOIN dbo.Deliveries d ON d.OrderID = o.OrderID
GROUP BY cn.NodeID, cn.CityName, cn.AreaName;
GO

ALTER PROCEDURE dbo.sp_RegisterUser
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

    IF EXISTS (SELECT 1 FROM dbo.Users WHERE LOWER(Email) = @Email)
    BEGIN
        RAISERROR('An account with this email already exists.', 16, 1);
        RETURN;
    END

    IF @Role NOT IN ('Customer', 'Zameendar')
    BEGIN
        RAISERROR('Self-registration is allowed for Customer or Zameendar only.', 16, 1);
        RETURN;
    END

    INSERT INTO dbo.Users (FullName, Email, Password, Phone, Role, SecurityQuestion, SecurityAnswer, CityArea)
    VALUES (@FullName, @Email, @Password, @Phone, @Role, @SecurityQuestion, @SecurityAnswer, @CityArea);
END;
GO
