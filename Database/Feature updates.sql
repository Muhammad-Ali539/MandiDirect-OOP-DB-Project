USE MandiDirectDB;
GO

SET ANSI_NULLS ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET ARITHABORT ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET QUOTED_IDENTIFIER ON;
SET NUMERIC_ROUNDABORT OFF;
GO

ALTER TABLE dbo.Users ALTER COLUMN Password NVARCHAR(256) NOT NULL;
GO

IF COL_LENGTH('dbo.Users', 'FailedLoginAttempts') IS NULL
    ALTER TABLE dbo.Users ADD FailedLoginAttempts INT NOT NULL
        CONSTRAINT DF_Users_FailedLoginAttempts DEFAULT (0) WITH VALUES;
GO

IF COL_LENGTH('dbo.Users', 'LoginAttemptWindowStart') IS NULL
    ALTER TABLE dbo.Users ADD LoginAttemptWindowStart DATETIME2(7) NULL;
GO

IF COL_LENGTH('dbo.Users', 'LoginLockoutEnd') IS NULL
    ALTER TABLE dbo.Users ADD LoginLockoutEnd DATETIME2(7) NULL;
GO

DECLARE @DemoPasswordHash NVARCHAR(256) =
    'AQAAAAIAAYagAAAAEGKXoGhK8nupY1XsBbUOROO72mhOc5jsWxSCQomRwj37vDtaDFxMS8QhUAhL8vm68w==';
UPDATE dbo.Users
SET Password = @DemoPasswordHash,
    FailedLoginAttempts = 0,
    LoginAttemptWindowStart = NULL,
    LoginLockoutEnd = NULL
WHERE LOWER(Email) IN (
    'admin@mandi.com',
    'farmer@mandi.com',
    'manager@mandi.com',
    'manager2@mandi.com',
    'manager3@mandi.com',
    'ali@mandi.com'
)
AND Password = N'1234';
GO

IF COL_LENGTH('dbo.Users', 'IsActive') IS NULL
    ALTER TABLE dbo.Users ADD IsActive BIT NOT NULL
        CONSTRAINT DF_Users_IsActive DEFAULT 1 WITH VALUES;
GO

IF COL_LENGTH('dbo.Users', 'FarmerApprovalStatus') IS NULL
    ALTER TABLE dbo.Users ADD FarmerApprovalStatus NVARCHAR(20) NOT NULL
        CONSTRAINT DF_Users_FarmerApprovalStatus DEFAULT 'Approved' WITH VALUES;
GO

IF NOT EXISTS (
    SELECT 1 FROM sys.check_constraints
    WHERE parent_object_id = OBJECT_ID('dbo.Users')
      AND name = 'CK_Users_FarmerApprovalStatus'
)
    ALTER TABLE dbo.Users
        ADD CONSTRAINT CK_Users_FarmerApprovalStatus
        CHECK (FarmerApprovalStatus IN ('Pending', 'Approved', 'Rejected'));
GO

IF OBJECT_ID('dbo.FarmerDetails', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.FarmerDetails (
        UserID INT NOT NULL PRIMARY KEY,
        FarmLocation NVARCHAR(150) NOT NULL,
        ProduceTypes NVARCHAR(500) NOT NULL,
        YearsFarmingExperience INT NOT NULL CHECK (YearsFarmingExperience >= 0),
        CONSTRAINT FK_FarmerDetails_Users FOREIGN KEY (UserID) REFERENCES dbo.Users(UserID)
    );
END;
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

IF COL_LENGTH('dbo.OrderItems', 'UnitFarmPrice') IS NULL
    ALTER TABLE dbo.OrderItems ADD UnitFarmPrice DECIMAL(10, 2) NULL;
GO

IF COL_LENGTH('dbo.ProducePrices', 'CreatedAt') IS NULL
    ALTER TABLE dbo.ProducePrices ADD CreatedAt DATETIME NOT NULL
        CONSTRAINT DF_ProducePrices_CreatedAt DEFAULT (GETDATE()) WITH VALUES;
GO

;WITH CurrentPriceRank AS
(
    SELECT PriceID,
           ROW_NUMBER() OVER (
               PARTITION BY ProduceID
               ORDER BY CreatedAt DESC, PriceID DESC
           ) AS RowNumber
    FROM dbo.ProducePrices
    WHERE IsCurrent = 1
)
UPDATE pp
SET IsCurrent = 0
FROM dbo.ProducePrices pp
JOIN CurrentPriceRank rank ON rank.PriceID = pp.PriceID
WHERE rank.RowNumber > 1;
GO

IF NOT EXISTS (
    SELECT 1 FROM sys.indexes
    WHERE object_id = OBJECT_ID('dbo.ProducePrices')
      AND name = 'UX_ProducePrices_OneCurrentPerProduce'
)
    CREATE UNIQUE INDEX UX_ProducePrices_OneCurrentPerProduce
        ON dbo.ProducePrices (ProduceID)
        WHERE IsCurrent = 1;
GO

UPDATE oi
SET UnitFarmPrice = pp.FarmPricePerKg
FROM dbo.OrderItems oi
JOIN dbo.ProducePrices pp
  ON pp.ProduceID = oi.ProduceID
 AND pp.IsCurrent = 1
WHERE oi.UnitFarmPrice IS NULL;
GO

IF EXISTS (SELECT 1 FROM dbo.OrderItems WHERE UnitFarmPrice IS NULL)
BEGIN
    ;THROW 51020, 'Order item farm prices could not be backfilled from current produce prices.', 1;
END;

ALTER TABLE dbo.OrderItems ALTER COLUMN UnitFarmPrice DECIMAL(10, 2) NOT NULL;
GO

IF COL_LENGTH('dbo.Payments', 'PaymentStatus') IS NULL
    ALTER TABLE dbo.Payments ADD PaymentStatus NVARCHAR(20) NOT NULL
        CONSTRAINT DF_Payments_PaymentStatus DEFAULT ('Paid') WITH VALUES;
GO

IF NOT EXISTS (
    SELECT 1 FROM sys.check_constraints
    WHERE parent_object_id = OBJECT_ID('dbo.Payments')
      AND name = 'CK_Payments_PaymentStatus'
)
    ALTER TABLE dbo.Payments
        ADD CONSTRAINT CK_Payments_PaymentStatus
        CHECK (PaymentStatus IN ('Paid', 'Refunded'));
GO

UPDATE pay
SET PaymentStatus = 'Refunded'
FROM dbo.Payments pay
JOIN dbo.Deliveries d ON d.OrderID = pay.OrderID
WHERE d.PickupStatus = 'Cancelled'
  AND pay.PaymentStatus = 'Paid';
GO

IF COL_LENGTH('dbo.Users', 'CityArea') IS NULL
    ALTER TABLE dbo.Users ADD CityArea NVARCHAR(100) NOT NULL
        CONSTRAINT DF_Users_CityArea DEFAULT N'Lahore - Model Town Hub' WITH VALUES;
GO

DECLARE @CityAreaDefaultName SYSNAME;
DECLARE @CityAreaDefaultDefinition NVARCHAR(4000);
DECLARE @DropCityAreaDefaultSql NVARCHAR(500);

SELECT @CityAreaDefaultName = dc.name,
       @CityAreaDefaultDefinition = dc.definition
FROM sys.default_constraints dc
JOIN sys.columns c ON c.object_id = dc.parent_object_id
                  AND c.column_id = dc.parent_column_id
WHERE dc.parent_object_id = OBJECT_ID('dbo.Users')
  AND c.name = 'CityArea';

IF @CityAreaDefaultDefinition IS NULL
   OR @CityAreaDefaultDefinition NOT LIKE N'%Lahore - Model Town Hub%'
BEGIN
    IF @CityAreaDefaultName IS NOT NULL
    BEGIN
        SET @DropCityAreaDefaultSql =
            N'ALTER TABLE dbo.Users DROP CONSTRAINT ' + QUOTENAME(@CityAreaDefaultName);
        EXEC sys.sp_executesql @DropCityAreaDefaultSql;
    END;

    ALTER TABLE dbo.Users
        ADD CONSTRAINT DF_Users_CityArea
        DEFAULT N'Lahore - Model Town Hub' FOR CityArea;
END;
GO

DECLARE @DemoCityAreas TABLE (
    Email NVARCHAR(100) NOT NULL PRIMARY KEY,
    CityArea NVARCHAR(100) NOT NULL
);
INSERT INTO @DemoCityAreas (Email, CityArea) VALUES
    ('admin@mandi.com', 'Lahore - Model Town Hub'),
    ('farmer@mandi.com', 'Lahore - Model Town Hub'),
    ('manager@mandi.com', 'Lahore - Model Town Hub'),
    ('manager2@mandi.com', 'Lahore - Johar Town Hub'),
    ('manager3@mandi.com', 'Lahore - Faisal Town'),
    ('ali@mandi.com', 'Lahore - Model Town Hub');

UPDATE u
SET CityArea = demo.CityArea
FROM dbo.Users u
JOIN @DemoCityAreas demo ON demo.Email = LOWER(u.Email)
WHERE EXISTS (
    SELECT 1
    FROM dbo.CityNodes cn
    WHERE cn.CityName + N' - ' + cn.AreaName = demo.CityArea
);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID('dbo.Orders') AND name = 'IX_Orders_CustomerID')
    CREATE INDEX IX_Orders_CustomerID ON dbo.Orders (CustomerID);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID('dbo.Orders') AND name = 'IX_Orders_NodeID')
    CREATE INDEX IX_Orders_NodeID ON dbo.Orders (NodeID);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID('dbo.OrderItems') AND name = 'IX_OrderItems_ProduceID')
    CREATE INDEX IX_OrderItems_ProduceID ON dbo.OrderItems (ProduceID);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID('dbo.Deliveries') AND name = 'IX_Deliveries_PickupStatus')
    CREATE INDEX IX_Deliveries_PickupStatus ON dbo.Deliveries (PickupStatus);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID('dbo.SupplyBatches') AND name = 'IX_SupplyBatches_NodeID_Status')
    CREATE INDEX IX_SupplyBatches_NodeID_Status ON dbo.SupplyBatches (NodeID, Status);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID('dbo.InventoryAlerts') AND name = 'IX_InventoryAlerts_IsRead')
    CREATE INDEX IX_InventoryAlerts_IsRead ON dbo.InventoryAlerts (IsRead);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID('dbo.SupportMessages') AND name = 'IX_SupportMessages_ReceiverID_IsRead')
    CREATE INDEX IX_SupportMessages_ReceiverID_IsRead ON dbo.SupportMessages (ReceiverID, IsRead);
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
    ISNULL(SUM(oi.QuantityKg * oi.UnitFarmPrice), 0) AS TotalFarmCost,
    ISNULL(SUM(oi.QuantityKg * (oi.UnitPrice - oi.UnitFarmPrice)), 0) AS NetProfit
FROM dbo.OrderItems oi
JOIN dbo.Deliveries d ON d.OrderID = oi.OrderID
WHERE d.PickupStatus <> 'Cancelled';
GO

CREATE OR ALTER VIEW dbo.vw_KPI_NodeSales AS
WITH NodeOrderSales AS (
    SELECT
        o.NodeID,
        COUNT(DISTINCT CASE WHEN d.PickupStatus <> 'Cancelled' THEN o.OrderID END) AS TotalOrders,
        SUM(CASE WHEN d.PickupStatus <> 'Cancelled' THEN o.TotalAmount ELSE 0 END) AS TotalSales
    FROM dbo.Orders o
    LEFT JOIN dbo.Deliveries d ON d.OrderID = o.OrderID
    GROUP BY o.NodeID
),
NodeProfit AS (
    SELECT
        o.NodeID,
        SUM(oi.QuantityKg * (oi.UnitPrice - oi.UnitFarmPrice)) AS TotalProfit
    FROM dbo.Orders o
    JOIN dbo.Deliveries d ON d.OrderID = o.OrderID
    JOIN dbo.OrderItems oi ON oi.OrderID = o.OrderID
    WHERE d.PickupStatus <> 'Cancelled'
    GROUP BY o.NodeID
),
HubSales AS (
    SELECT
        cn.NodeID,
        cn.CityName,
        cn.AreaName,
        ISNULL(s.TotalOrders, 0) AS TotalOrders,
        ISNULL(s.TotalSales, 0) AS TotalSales,
        ISNULL(p.TotalProfit, 0) AS TotalProfit
    FROM dbo.CityNodes cn
    LEFT JOIN NodeOrderSales s ON s.NodeID = cn.NodeID
    LEFT JOIN NodeProfit p ON p.NodeID = cn.NodeID
)
SELECT
    NodeID,
    CityName,
    AreaName,
    TotalOrders,
    TotalSales,
    TotalProfit,
    CAST(CASE
        WHEN MAX(TotalSales) OVER () = 0 THEN 0
        ELSE TotalSales * 100.0 / MAX(TotalSales) OVER ()
    END AS DECIMAL(6, 2)) AS SalesPercent,
    ROW_NUMBER() OVER (ORDER BY TotalSales DESC, CityName, AreaName) AS SalesRank
FROM HubSales;
GO

CREATE OR ALTER PROCEDURE dbo.sp_RegisterUser
    @FullName NVARCHAR(100),
    @Email NVARCHAR(100),
    @Password NVARCHAR(256),
    @Phone NVARCHAR(20),
    @Role NVARCHAR(20),
    @CityArea NVARCHAR(100),
    @FarmLocation NVARCHAR(150) = NULL,
    @ProduceTypes NVARCHAR(500) = NULL,
    @YearsFarmingExperience INT = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    SET @Email = LOWER(LTRIM(RTRIM(@Email)));

    IF NULLIF(LTRIM(RTRIM(@FullName)), '') IS NULL
       OR NULLIF(LTRIM(RTRIM(@Email)), '') IS NULL
       OR NULLIF(LTRIM(RTRIM(@Password)), '') IS NULL
       OR NULLIF(LTRIM(RTRIM(@Phone)), '') IS NULL
       OR NULLIF(LTRIM(RTRIM(@CityArea)), '') IS NULL
    BEGIN
        RAISERROR('Complete all required registration fields.', 16, 1);
        RETURN;
    END

    IF @Role IS NULL OR @Role NOT IN ('Customer', 'Zameendar')
    BEGIN
        RAISERROR('Self-registration is allowed for Customer or Zameendar only.', 16, 1);
        RETURN;
    END

    IF @Role = 'Zameendar'
       AND (NULLIF(LTRIM(RTRIM(@FarmLocation)), '') IS NULL
            OR NULLIF(LTRIM(RTRIM(@ProduceTypes)), '') IS NULL
            OR @YearsFarmingExperience IS NULL
            OR @YearsFarmingExperience < 0)
    BEGIN
        RAISERROR('Enter the required farmer details and zero or more years of experience.', 16, 1);
        RETURN;
    END

    IF EXISTS (SELECT 1 FROM dbo.Users WHERE LOWER(LTRIM(RTRIM(Email))) = @Email)
    BEGIN
        RAISERROR('An account with this email already exists.', 16, 1);
        RETURN;
    END

    BEGIN TRY
        BEGIN TRANSACTION;

        INSERT INTO dbo.Users
            (FullName, Email, Password, Phone, Role, CityArea, IsActive, FarmerApprovalStatus)
        VALUES
            (LTRIM(RTRIM(@FullName)), @Email, @Password, LTRIM(RTRIM(@Phone)), @Role,
             LTRIM(RTRIM(@CityArea)),
             CASE WHEN @Role = 'Zameendar' THEN 0 ELSE 1 END,
             CASE WHEN @Role = 'Zameendar' THEN 'Pending' ELSE 'Approved' END);

        IF @Role = 'Zameendar'
        BEGIN
            INSERT INTO dbo.FarmerDetails
                (UserID, FarmLocation, ProduceTypes, YearsFarmingExperience)
            VALUES
                (CONVERT(INT, SCOPE_IDENTITY()), LTRIM(RTRIM(@FarmLocation)),
                 LTRIM(RTRIM(@ProduceTypes)), @YearsFarmingExperience);
        END;

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
GO

IF COL_LENGTH('dbo.CityNodes', 'IsActive') IS NULL
    ALTER TABLE dbo.CityNodes ADD IsActive BIT NOT NULL
        CONSTRAINT DF_CityNodes_IsActive DEFAULT 1 WITH VALUES;
GO

IF COL_LENGTH('dbo.Produce', 'IsActive') IS NULL
    ALTER TABLE dbo.Produce ADD IsActive BIT NOT NULL
        CONSTRAINT DF_Produce_IsActive DEFAULT 1 WITH VALUES;
GO

IF EXISTS (
    SELECT 1 FROM sys.columns
    WHERE object_id = OBJECT_ID('dbo.CityNodes')
      AND name = 'ManagerID'
      AND is_nullable = 0
)
    ALTER TABLE dbo.CityNodes ALTER COLUMN ManagerID INT NULL;
GO

CREATE OR ALTER PROCEDURE dbo.sp_AddHub
    @CityName NVARCHAR(50),
    @AreaName NVARCHAR(80),
    @ManagerID INT,
    @OpenTime TIME,
    @CloseTime TIME,
    @DaysOpen NVARCHAR(50)
AS
BEGIN
    SET NOCOUNT ON;

    IF NULLIF(LTRIM(RTRIM(@CityName)), '') IS NULL
       OR NULLIF(LTRIM(RTRIM(@AreaName)), '') IS NULL
       OR NULLIF(LTRIM(RTRIM(@DaysOpen)), '') IS NULL
       OR @CloseTime <= @OpenTime
    BEGIN
        RAISERROR('Enter valid hub details and opening hours.', 16, 1);
        RETURN;
    END;

    IF NOT EXISTS (
        SELECT 1 FROM dbo.Users
        WHERE UserID = @ManagerID AND Role = 'NodeManager' AND IsActive = 1
    )
    BEGIN
        RAISERROR('Select an active Node Manager.', 16, 1);
        RETURN;
    END;

    IF EXISTS (
        SELECT 1 FROM dbo.CityNodes
        WHERE LOWER(LTRIM(RTRIM(CityName))) = LOWER(LTRIM(RTRIM(@CityName)))
          AND LOWER(LTRIM(RTRIM(AreaName))) = LOWER(LTRIM(RTRIM(@AreaName)))
    )
    BEGIN
        RAISERROR('A hub with this city and area already exists.', 16, 1);
        RETURN;
    END;

    IF EXISTS (
        SELECT 1 FROM dbo.CityNodes
        WHERE ManagerID = @ManagerID AND IsActive = 1
    )
    BEGIN
        RAISERROR('This Node Manager is already assigned to an active hub.', 16, 1);
        RETURN;
    END;

    BEGIN TRY
        BEGIN TRANSACTION;

        INSERT INTO dbo.CityNodes (CityName, AreaName, ManagerID, OpenTime, CloseTime, DaysOpen)
        VALUES (LTRIM(RTRIM(@CityName)), LTRIM(RTRIM(@AreaName)), @ManagerID,
                @OpenTime, @CloseTime, LTRIM(RTRIM(@DaysOpen)));

        DECLARE @NewNodeID INT = CONVERT(INT, SCOPE_IDENTITY());

        INSERT INTO dbo.NodeInventory (NodeID, ProduceID, AvailableKg)
        SELECT @NewNodeID, p.ProduceID, 0
        FROM dbo.Produce p
        WHERE p.IsActive = 1
          AND NOT EXISTS (
              SELECT 1 FROM dbo.NodeInventory ni
              WHERE ni.NodeID = @NewNodeID AND ni.ProduceID = p.ProduceID
          );

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_UpdateHub
    @NodeID INT,
    @CityName NVARCHAR(50),
    @AreaName NVARCHAR(80),
    @ManagerID INT,
    @OpenTime TIME,
    @CloseTime TIME,
    @DaysOpen NVARCHAR(50)
AS
BEGIN
    SET NOCOUNT ON;

    IF NULLIF(LTRIM(RTRIM(@CityName)), '') IS NULL
       OR NULLIF(LTRIM(RTRIM(@AreaName)), '') IS NULL
       OR NULLIF(LTRIM(RTRIM(@DaysOpen)), '') IS NULL
       OR @CloseTime <= @OpenTime
    BEGIN
        RAISERROR('Enter valid hub details and opening hours.', 16, 1);
        RETURN;
    END;

    IF NOT EXISTS (SELECT 1 FROM dbo.CityNodes WHERE NodeID = @NodeID)
    BEGIN
        RAISERROR('The hub was not found.', 16, 1);
        RETURN;
    END;

    IF NOT EXISTS (
        SELECT 1 FROM dbo.Users
        WHERE UserID = @ManagerID AND Role = 'NodeManager' AND IsActive = 1
    )
    BEGIN
        RAISERROR('Select an active Node Manager.', 16, 1);
        RETURN;
    END;

    IF EXISTS (
        SELECT 1 FROM dbo.CityNodes
        WHERE LOWER(LTRIM(RTRIM(CityName))) = LOWER(LTRIM(RTRIM(@CityName)))
          AND LOWER(LTRIM(RTRIM(AreaName))) = LOWER(LTRIM(RTRIM(@AreaName)))
          AND NodeID <> @NodeID
    )
    BEGIN
        RAISERROR('A hub with this city and area already exists.', 16, 1);
        RETURN;
    END;

    IF EXISTS (
        SELECT 1 FROM dbo.CityNodes
        WHERE ManagerID = @ManagerID AND IsActive = 1 AND NodeID <> @NodeID
    )
    BEGIN
        RAISERROR('This Node Manager is already assigned to an active hub.', 16, 1);
        RETURN;
    END;

    UPDATE dbo.CityNodes
    SET CityName = LTRIM(RTRIM(@CityName)),
        AreaName = LTRIM(RTRIM(@AreaName)),
        ManagerID = @ManagerID,
        OpenTime = @OpenTime,
        CloseTime = @CloseTime,
        DaysOpen = LTRIM(RTRIM(@DaysOpen))
    WHERE NodeID = @NodeID;
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_DeleteHub
    @NodeID INT
AS
BEGIN
    SET NOCOUNT ON;

    IF NOT EXISTS (SELECT 1 FROM dbo.CityNodes WHERE NodeID = @NodeID)
    BEGIN
        RAISERROR('The hub was not found.', 16, 1);
        RETURN;
    END;

    IF EXISTS (
        SELECT 1
        FROM dbo.Orders o
        JOIN dbo.Deliveries d ON d.OrderID = o.OrderID
        WHERE o.NodeID = @NodeID AND d.PickupStatus = 'ReadyForPickup'
    )
    BEGIN
        RAISERROR('This hub cannot be switched off while it has ReadyForPickup orders.', 16, 1);
        RETURN;
    END;

    UPDATE dbo.CityNodes SET IsActive = 0 WHERE NodeID = @NodeID;
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_RestoreHub
    @NodeID INT
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @ManagerID INT;
    SELECT @ManagerID = ManagerID
    FROM dbo.CityNodes
    WHERE NodeID = @NodeID;

    IF NOT EXISTS (SELECT 1 FROM dbo.CityNodes WHERE NodeID = @NodeID)
    BEGIN
        RAISERROR('The hub was not found.', 16, 1);
        RETURN;
    END;

    IF @ManagerID IS NULL
       OR NOT EXISTS (
           SELECT 1 FROM dbo.Users
           WHERE UserID = @ManagerID AND Role = 'NodeManager' AND IsActive = 1
       )
    BEGIN
        RAISERROR('Assign an active Node Manager before restoring this hub.', 16, 1);
        RETURN;
    END;

    IF EXISTS (
        SELECT 1 FROM dbo.CityNodes
        WHERE ManagerID = @ManagerID AND IsActive = 1 AND NodeID <> @NodeID
    )
    BEGIN
        RAISERROR('This Node Manager is already assigned to another active hub.', 16, 1);
        RETURN;
    END;

    BEGIN TRY
        BEGIN TRANSACTION;

        UPDATE dbo.CityNodes SET IsActive = 1 WHERE NodeID = @NodeID;

        INSERT INTO dbo.NodeInventory (NodeID, ProduceID, AvailableKg)
        SELECT @NodeID, p.ProduceID, 0
        FROM dbo.Produce p
        WHERE p.IsActive = 1
          AND NOT EXISTS (
              SELECT 1 FROM dbo.NodeInventory ni
              WHERE ni.NodeID = @NodeID AND ni.ProduceID = p.ProduceID
          );

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_AddProduce
    @ProduceName NVARCHAR(80),
    @CategoryID INT,
    @ImageUrl NVARCHAR(300),
    @Description NVARCHAR(500),
    @FarmPricePerKg DECIMAL(10, 2),
    @RetailPricePerKg DECIMAL(10, 2)
AS
BEGIN
    SET NOCOUNT ON;

    IF NULLIF(LTRIM(RTRIM(@ProduceName)), '') IS NULL
       OR @FarmPricePerKg <= 0 OR @RetailPricePerKg <= @FarmPricePerKg
    BEGIN
        RAISERROR('Enter a produce name and positive prices with retail above farm price.', 16, 1);
        RETURN;
    END;

    IF NOT EXISTS (SELECT 1 FROM dbo.Categories WHERE CategoryID = @CategoryID)
    BEGIN
        RAISERROR('Select a valid produce category.', 16, 1);
        RETURN;
    END;

    IF EXISTS (
        SELECT 1 FROM dbo.Produce
        WHERE LOWER(LTRIM(RTRIM(ProduceName))) = LOWER(LTRIM(RTRIM(@ProduceName)))
    )
    BEGIN
        RAISERROR('Produce with this name already exists.', 16, 1);
        RETURN;
    END;

    BEGIN TRY
        BEGIN TRANSACTION;

        INSERT INTO dbo.Produce (CategoryID, ProduceName, Unit, ImageUrl, Description)
        VALUES (@CategoryID, LTRIM(RTRIM(@ProduceName)), 'Kg',
                LTRIM(RTRIM(@ImageUrl)), LTRIM(RTRIM(@Description)));

        DECLARE @ProduceID INT = CONVERT(INT, SCOPE_IDENTITY());
        INSERT INTO dbo.ProducePrices (ProduceID, FarmPricePerKg, RetailPricePerKg, IsCurrent)
        VALUES (@ProduceID, @FarmPricePerKg, @RetailPricePerKg, 1);

        INSERT INTO dbo.NodeInventory (NodeID, ProduceID, AvailableKg)
        SELECT n.NodeID, @ProduceID, 0
        FROM dbo.CityNodes n
        WHERE n.IsActive = 1
          AND NOT EXISTS (
              SELECT 1 FROM dbo.NodeInventory ni
              WHERE ni.NodeID = n.NodeID AND ni.ProduceID = @ProduceID
          );

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_UpdateProduce
    @ProduceID INT,
    @ProduceName NVARCHAR(80),
    @CategoryID INT,
    @ImageUrl NVARCHAR(300),
    @Description NVARCHAR(500),
    @FarmPricePerKg DECIMAL(10, 2),
    @RetailPricePerKg DECIMAL(10, 2)
AS
BEGIN
    SET NOCOUNT ON;

    IF NULLIF(LTRIM(RTRIM(@ProduceName)), '') IS NULL
       OR @FarmPricePerKg <= 0 OR @RetailPricePerKg <= @FarmPricePerKg
    BEGIN
        RAISERROR('Enter a produce name and positive prices with retail above farm price.', 16, 1);
        RETURN;
    END;

    IF NOT EXISTS (SELECT 1 FROM dbo.Categories WHERE CategoryID = @CategoryID)
    BEGIN
        RAISERROR('Select a valid produce category.', 16, 1);
        RETURN;
    END;

    IF NOT EXISTS (SELECT 1 FROM dbo.Produce WHERE ProduceID = @ProduceID)
    BEGIN
        RAISERROR('The produce item was not found.', 16, 1);
        RETURN;
    END;

    IF EXISTS (
        SELECT 1 FROM dbo.Produce
        WHERE LOWER(LTRIM(RTRIM(ProduceName))) = LOWER(LTRIM(RTRIM(@ProduceName)))
          AND ProduceID <> @ProduceID
    )
    BEGIN
        RAISERROR('Produce with this name already exists.', 16, 1);
        RETURN;
    END;

    BEGIN TRY
        BEGIN TRANSACTION;

        UPDATE dbo.Produce
        SET CategoryID = @CategoryID, ProduceName = LTRIM(RTRIM(@ProduceName)),
            ImageUrl = LTRIM(RTRIM(@ImageUrl)), Description = LTRIM(RTRIM(@Description))
        WHERE ProduceID = @ProduceID;

        UPDATE dbo.ProducePrices SET IsCurrent = 0
        WHERE ProduceID = @ProduceID AND IsCurrent = 1;

        INSERT INTO dbo.ProducePrices (ProduceID, FarmPricePerKg, RetailPricePerKg, IsCurrent)
        VALUES (@ProduceID, @FarmPricePerKg, @RetailPricePerKg, 1);

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_DeleteProduce
    @ProduceID INT
AS
BEGIN
    SET NOCOUNT ON;
    IF NOT EXISTS (SELECT 1 FROM dbo.Produce WHERE ProduceID = @ProduceID)
    BEGIN
        RAISERROR('The produce item was not found.', 16, 1);
        RETURN;
    END;

    UPDATE dbo.Produce SET IsActive = 0 WHERE ProduceID = @ProduceID;
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_RestoreProduce
    @ProduceID INT
AS
BEGIN
    SET NOCOUNT ON;

    IF NOT EXISTS (SELECT 1 FROM dbo.Produce WHERE ProduceID = @ProduceID)
    BEGIN
        RAISERROR('The produce item was not found.', 16, 1);
        RETURN;
    END;

    BEGIN TRY
        BEGIN TRANSACTION;

        UPDATE dbo.Produce SET IsActive = 1 WHERE ProduceID = @ProduceID;

        INSERT INTO dbo.NodeInventory (NodeID, ProduceID, AvailableKg)
        SELECT n.NodeID, @ProduceID, 0
        FROM dbo.CityNodes n
        WHERE n.IsActive = 1
          AND NOT EXISTS (
              SELECT 1 FROM dbo.NodeInventory ni
              WHERE ni.NodeID = n.NodeID AND ni.ProduceID = @ProduceID
          );

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_AddManagedUser
    @FullName NVARCHAR(100),
    @Email NVARCHAR(100),
    @Password NVARCHAR(256),
    @Phone NVARCHAR(20),
    @Role NVARCHAR(20),
    @CityArea NVARCHAR(100)
AS
BEGIN
    SET NOCOUNT ON;
    SET @Email = LOWER(LTRIM(RTRIM(@Email)));

    IF NULLIF(LTRIM(RTRIM(@FullName)), '') IS NULL
       OR NULLIF(LTRIM(RTRIM(@Phone)), '') IS NULL
       OR @Role NOT IN ('Admin', 'NodeManager')
    BEGIN
        RAISERROR('Enter valid user details. Only Admin and NodeManager accounts can be added here.', 16, 1);
        RETURN;
    END;

    IF EXISTS (SELECT 1 FROM dbo.Users WHERE LOWER(LTRIM(RTRIM(Email))) = @Email)
    BEGIN
        RAISERROR('An account with this email already exists.', 16, 1);
        RETURN;
    END;

    IF NOT EXISTS (
        SELECT 1 FROM dbo.CityNodes
        WHERE CityName + ' - ' + AreaName = @CityArea AND IsActive = 1
    )
    BEGIN
        RAISERROR('Select an active hub.', 16, 1);
        RETURN;
    END;

    INSERT INTO dbo.Users (FullName, Email, Password, Phone, Role, CityArea)
    VALUES (LTRIM(RTRIM(@FullName)), @Email, @Password,
            LTRIM(RTRIM(@Phone)), @Role, LTRIM(RTRIM(@CityArea)));
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_UpdateManagedUser
    @UserID INT,
    @FullName NVARCHAR(100),
    @Phone NVARCHAR(20),
    @CityArea NVARCHAR(100)
AS
BEGIN
    SET NOCOUNT ON;

    IF NULLIF(LTRIM(RTRIM(@FullName)), '') IS NULL
       OR NULLIF(LTRIM(RTRIM(@Phone)), '') IS NULL
    BEGIN
        RAISERROR('Name and phone are required.', 16, 1);
        RETURN;
    END;

    IF NOT EXISTS (
        SELECT 1 FROM dbo.CityNodes
        WHERE CityName + ' - ' + AreaName = @CityArea AND IsActive = 1
    )
    BEGIN
        RAISERROR('Select an active hub.', 16, 1);
        RETURN;
    END;

    UPDATE dbo.Users
    SET FullName = LTRIM(RTRIM(@FullName)),
        Phone = LTRIM(RTRIM(@Phone)),
        CityArea = LTRIM(RTRIM(@CityArea))
    WHERE UserID = @UserID;

    IF @@ROWCOUNT = 0
        RAISERROR('The user was not found.', 16, 1);
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_SetManagedUserActive
    @UserID INT,
    @IsActive BIT,
    @AdminUserID INT
AS
BEGIN
    SET NOCOUNT ON;

    IF @UserID = @AdminUserID AND @IsActive = 0
    BEGIN
        RAISERROR('You cannot deactivate your own account.', 16, 1);
        RETURN;
    END;

    IF @IsActive = 1 AND EXISTS (
        SELECT 1 FROM dbo.Users
        WHERE UserID = @UserID
          AND Role = 'Zameendar'
          AND FarmerApprovalStatus <> 'Approved'
    )
    BEGIN
        RAISERROR('A farmer must be approved before the account can be activated.', 16, 1);
        RETURN;
    END;

    UPDATE dbo.Users SET IsActive = @IsActive WHERE UserID = @UserID;
    IF @@ROWCOUNT = 0
        RAISERROR('The user was not found.', 16, 1);
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_ReviewFarmerRegistration
    @UserID INT,
    @Approve BIT
AS
BEGIN
    SET NOCOUNT ON;

    IF @Approve IS NULL
    BEGIN
        RAISERROR('Choose approve or reject.', 16, 1);
        RETURN;
    END;

    BEGIN TRY
        BEGIN TRANSACTION;

        IF NOT EXISTS (
            SELECT 1 FROM dbo.Users WITH (UPDLOCK, HOLDLOCK)
            WHERE UserID = @UserID
              AND Role = 'Zameendar'
              AND FarmerApprovalStatus = 'Pending'
        )
            THROW 50012, 'This farmer registration is no longer pending review.', 1;

        UPDATE dbo.Users
        SET FarmerApprovalStatus = CASE WHEN @Approve = 1 THEN 'Approved' ELSE 'Rejected' END,
            IsActive = @Approve
        WHERE UserID = @UserID;

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_UpdateAnnouncement
    @AnnouncementID INT,
    @Title NVARCHAR(100),
    @MessageText NVARCHAR(1000),
    @Audience NVARCHAR(20)
AS
BEGIN
    SET NOCOUNT ON;

    IF NULLIF(LTRIM(RTRIM(@Title)), '') IS NULL
       OR NULLIF(LTRIM(RTRIM(@MessageText)), '') IS NULL
       OR @Audience NOT IN ('Farmers', 'Customers', 'Everyone')
    BEGIN
        RAISERROR('Enter a title, message, and valid announcement audience.', 16, 1);
        RETURN;
    END;

    UPDATE dbo.Announcements
    SET Title = LTRIM(RTRIM(@Title)),
        MessageText = LTRIM(RTRIM(@MessageText)),
        Audience = @Audience
    WHERE AnnouncementID = @AnnouncementID;

    IF @@ROWCOUNT = 0
        RAISERROR('The announcement was not found.', 16, 1);
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_DeleteAnnouncement
    @AnnouncementID INT
AS
BEGIN
    SET NOCOUNT ON;

    BEGIN TRY
        DELETE FROM dbo.Announcements
        WHERE AnnouncementID = @AnnouncementID;

        IF @@ROWCOUNT = 0
            RAISERROR('The announcement was not found.', 16, 1);
    END TRY
    BEGIN CATCH
        IF ERROR_NUMBER() = 547
            THROW 51001, 'This announcement cannot be deleted because it is referenced by other records.', 1;
        THROW;
    END CATCH;
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_SetAnnouncementActive
    @AnnouncementID INT,
    @IsActive BIT
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE dbo.Announcements
    SET IsActive = @IsActive
    WHERE AnnouncementID = @AnnouncementID;

    IF @@ROWCOUNT = 0
        RAISERROR('The announcement was not found.', 16, 1);
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_AddSupplyBatch
    @ZameendarID INT,
    @NodeID INT,
    @ProduceID INT,
    @SuppliedKg DECIMAL(10, 2),
    @HarvestDate DATE,
    @ExpiryDate DATE
AS
BEGIN
    SET NOCOUNT ON;

    IF @SuppliedKg <= 0 OR @ExpiryDate <= @HarvestDate
    BEGIN
        RAISERROR('Enter a positive weight and an expiry date after harvest.', 16, 1);
        RETURN;
    END;

    IF NOT EXISTS (
        SELECT 1 FROM dbo.CityNodes n
        JOIN dbo.Users u ON u.UserID = n.ManagerID
        WHERE n.NodeID = @NodeID AND n.IsActive = 1
          AND u.Role = 'NodeManager' AND u.IsActive = 1
    )
    BEGIN
        RAISERROR('Select an active hub with an active Node Manager.', 16, 1);
        RETURN;
    END;

    IF NOT EXISTS (
        SELECT 1 FROM dbo.Produce WHERE ProduceID = @ProduceID AND IsActive = 1
    )
    BEGIN
        RAISERROR('Select an active produce item.', 16, 1);
        RETURN;
    END;

    INSERT INTO dbo.SupplyBatches
        (ZameendarID, NodeID, ProduceID, SuppliedKg, HarvestDate, ExpiryDate, Status)
    VALUES
        (@ZameendarID, @NodeID, @ProduceID, @SuppliedKg, @HarvestDate, @ExpiryDate, 'Pending');
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_AddSupplyBatchForAllHubs
    @ZameendarID INT,
    @ProduceID INT,
    @SuppliedKg DECIMAL(10, 2),
    @HarvestDate DATE,
    @ExpiryDate DATE,
    @BatchesCreated INT OUTPUT
AS
BEGIN
    SET NOCOUNT ON;

    IF @SuppliedKg <= 0 OR @ExpiryDate <= @HarvestDate
    BEGIN
        RAISERROR('Enter a positive weight and an expiry date after harvest.', 16, 1);
        RETURN;
    END;

    IF NOT EXISTS (
        SELECT 1 FROM dbo.Users WHERE UserID = @ZameendarID AND Role = 'Zameendar' AND IsActive = 1
    )
    BEGIN
        RAISERROR('The active farmer account was not found.', 16, 1);
        RETURN;
    END;

    IF NOT EXISTS (
        SELECT 1 FROM dbo.Produce WHERE ProduceID = @ProduceID AND IsActive = 1
    )
    BEGIN
        RAISERROR('Select an active produce item.', 16, 1);
        RETURN;
    END;

    BEGIN TRY
        BEGIN TRANSACTION;

        INSERT INTO dbo.SupplyBatches
            (ZameendarID, NodeID, ProduceID, SuppliedKg, HarvestDate, ExpiryDate, Status)
        SELECT @ZameendarID, n.NodeID, @ProduceID, @SuppliedKg,
               @HarvestDate, @ExpiryDate, 'Pending'
        FROM dbo.CityNodes n
        JOIN dbo.Users manager ON manager.UserID = n.ManagerID
        WHERE n.IsActive = 1
          AND manager.Role = 'NodeManager'
          AND manager.IsActive = 1;

        SET @BatchesCreated = @@ROWCOUNT;
        IF @BatchesCreated = 0
            RAISERROR('There are no active hubs with an active Node Manager.', 16, 1);

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_GetFarmerBatchHubs
AS
BEGIN
    SET NOCOUNT ON;

    SELECT n.NodeID, n.CityName, n.AreaName, n.IsActive,
           CONVERT(VARCHAR(5), n.OpenTime, 108) AS OpenTime,
           CONVERT(VARCHAR(5), n.CloseTime, 108) AS CloseTime,
           n.DaysOpen,
           u.FullName AS ManagerName,
           CAST(CASE WHEN n.IsActive = 1 AND u.Role = 'NodeManager' AND u.IsActive = 1
                     THEN 1 ELSE 0 END AS BIT) AS CanReceiveBatches
    FROM dbo.CityNodes n
    LEFT JOIN dbo.Users u ON u.UserID = n.ManagerID
    ORDER BY n.CityName, n.AreaName;
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_GetManagerHub
    @ManagerID INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT n.NodeID, n.CityName, n.AreaName,
           CONVERT(VARCHAR(5), n.OpenTime, 108) AS OpenTime,
           CONVERT(VARCHAR(5), n.CloseTime, 108) AS CloseTime,
           n.DaysOpen
    FROM dbo.CityNodes n
    JOIN dbo.Users u ON u.UserID = n.ManagerID
    WHERE n.ManagerID = @ManagerID
      AND n.IsActive = 1
      AND u.Role = 'NodeManager'
      AND u.IsActive = 1;
END;
GO

IF COL_LENGTH('dbo.SupplyBatches', 'IsActive') IS NULL
    ALTER TABLE dbo.SupplyBatches ADD IsActive BIT NOT NULL
        CONSTRAINT DF_SupplyBatches_IsActive DEFAULT 1 WITH VALUES;
GO

CREATE OR ALTER PROCEDURE dbo.sp_GetPendingManagerBatches
    @ManagerID INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT sb.BatchID, cn.CityName, cn.AreaName, p.ProduceName,
           sb.SuppliedKg, sb.HarvestDate, sb.ExpiryDate
    FROM dbo.SupplyBatches sb
    JOIN dbo.CityNodes cn ON cn.NodeID = sb.NodeID
    JOIN dbo.Users manager
      ON manager.UserID = cn.ManagerID
     AND manager.Role = 'NodeManager'
     AND manager.IsActive = 1
    JOIN dbo.Produce p ON p.ProduceID = sb.ProduceID
    WHERE cn.ManagerID = @ManagerID
      AND cn.IsActive = 1
      AND sb.Status = 'Pending'
      AND sb.IsActive = 1
    ORDER BY sb.BatchID;
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_SearchFarmerBatches
    @FarmerID INT,
    @SearchTerm NVARCHAR(120) = NULL,
    @PageNumber INT = 1,
    @PageSize INT = 20
AS
BEGIN
    SET NOCOUNT ON;
    SET @SearchTerm = NULLIF(LTRIM(RTRIM(@SearchTerm)), '');
    SET @PageNumber = CASE WHEN @PageNumber < 1 THEN 1 ELSE @PageNumber END;
    SET @PageSize = CASE WHEN @PageSize < 1 OR @PageSize > 100 THEN 20 ELSE @PageSize END;

    SELECT sb.BatchID, cn.CityName, cn.AreaName, p.ProduceName,
           sb.SuppliedKg, sb.HarvestDate, sb.ExpiryDate, sb.Status,
           COUNT(*) OVER() AS TotalRows
    FROM dbo.SupplyBatches sb
    JOIN dbo.CityNodes cn ON cn.NodeID = sb.NodeID
    JOIN dbo.Produce p ON p.ProduceID = sb.ProduceID
    WHERE sb.ZameendarID = @FarmerID
      AND sb.IsActive = 1
      AND (
          @SearchTerm IS NULL
          OR CONVERT(NVARCHAR(20), sb.BatchID) LIKE N'%' + @SearchTerm + N'%'
          OR p.ProduceName LIKE N'%' + @SearchTerm + N'%'
          OR cn.CityName LIKE N'%' + @SearchTerm + N'%'
          OR cn.AreaName LIKE N'%' + @SearchTerm + N'%'
      )
    ORDER BY sb.BatchID DESC
    OFFSET (@PageNumber - 1) * @PageSize ROWS
    FETCH NEXT @PageSize ROWS ONLY;
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_SearchManagerBatches
    @ManagerID INT,
    @SearchTerm NVARCHAR(120) = NULL,
    @PageNumber INT = 1,
    @PageSize INT = 20
AS
BEGIN
    SET NOCOUNT ON;
    SET @SearchTerm = NULLIF(LTRIM(RTRIM(@SearchTerm)), '');
    SET @PageNumber = CASE WHEN @PageNumber < 1 THEN 1 ELSE @PageNumber END;
    SET @PageSize = CASE WHEN @PageSize < 1 OR @PageSize > 100 THEN 20 ELSE @PageSize END;

    SELECT sb.BatchID, u.FullName AS FarmerName, cn.CityName, cn.AreaName,
           p.ProduceName, sb.SuppliedKg, sb.HarvestDate, sb.ExpiryDate, sb.Status,
           COUNT(*) OVER() AS TotalRows
    FROM dbo.SupplyBatches sb
    JOIN dbo.Users u ON u.UserID = sb.ZameendarID
    JOIN dbo.CityNodes cn ON cn.NodeID = sb.NodeID
    JOIN dbo.Users manager
      ON manager.UserID = cn.ManagerID
     AND manager.Role = 'NodeManager'
     AND manager.IsActive = 1
    JOIN dbo.Produce p ON p.ProduceID = sb.ProduceID
    WHERE sb.IsActive = 1
      AND cn.ManagerID = @ManagerID
      AND cn.IsActive = 1
      AND (
          @SearchTerm IS NULL
          OR CONVERT(NVARCHAR(20), sb.BatchID) LIKE N'%' + @SearchTerm + N'%'
          OR p.ProduceName LIKE N'%' + @SearchTerm + N'%'
          OR cn.CityName LIKE N'%' + @SearchTerm + N'%'
          OR cn.AreaName LIKE N'%' + @SearchTerm + N'%'
      )
    ORDER BY sb.BatchID DESC
    OFFSET (@PageNumber - 1) * @PageSize ROWS
    FETCH NEXT @PageSize ROWS ONLY;
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_SearchCustomerOrders
    @CustomerID INT,
    @Status NVARCHAR(30) = NULL,
    @SearchTerm NVARCHAR(120) = NULL,
    @PageNumber INT = 1,
    @PageSize INT = 20
AS
BEGIN
    SET NOCOUNT ON;
    SET @Status = COALESCE(NULLIF(LTRIM(RTRIM(@Status)), ''), 'Active');
    SET @SearchTerm = NULLIF(LTRIM(RTRIM(@SearchTerm)), '');
    SET @PageNumber = CASE WHEN @PageNumber < 1 THEN 1 ELSE @PageNumber END;
    SET @PageSize = CASE WHEN @PageSize < 1 OR @PageSize > 100 THEN 20 ELSE @PageSize END;

    SELECT o.OrderID, o.OrderDate, o.TotalAmount, cn.CityName, cn.AreaName,
           p.ProduceName, oi.QuantityKg, d.ReceiptCode, d.PickupStatus,
           COUNT(*) OVER() AS TotalRows
    FROM dbo.Orders o
    JOIN dbo.OrderItems oi ON oi.OrderID = o.OrderID
    JOIN dbo.Deliveries d ON d.OrderID = o.OrderID
    JOIN dbo.CityNodes cn ON cn.NodeID = o.NodeID
    JOIN dbo.Produce p ON p.ProduceID = oi.ProduceID
    WHERE o.CustomerID = @CustomerID
      AND (
          @Status = 'All'
          OR (@Status = 'Active' AND d.PickupStatus <> 'Cancelled')
          OR (@Status = 'ReadyForPickup' AND d.PickupStatus = 'ReadyForPickup')
          OR (@Status = 'Completed' AND d.PickupStatus = 'Collected')
          OR (@Status = 'Cancelled' AND d.PickupStatus = 'Cancelled')
      )
      AND (
          @SearchTerm IS NULL
          OR CONVERT(NVARCHAR(20), o.OrderID) LIKE N'%' + @SearchTerm + N'%'
          OR d.ReceiptCode LIKE N'%' + @SearchTerm + N'%'
          OR p.ProduceName LIKE N'%' + @SearchTerm + N'%'
          OR cn.CityName LIKE N'%' + @SearchTerm + N'%'
          OR cn.AreaName LIKE N'%' + @SearchTerm + N'%'
      )
    ORDER BY o.OrderDate DESC, o.OrderID DESC
    OFFSET (@PageNumber - 1) * @PageSize ROWS
    FETCH NEXT @PageSize ROWS ONLY;
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_SearchManagerOrders
    @ManagerID INT,
    @Status NVARCHAR(30) = NULL,
    @SearchTerm NVARCHAR(120) = NULL,
    @PageNumber INT = 1,
    @PageSize INT = 20
AS
BEGIN
    SET NOCOUNT ON;
    SET @Status = COALESCE(NULLIF(LTRIM(RTRIM(@Status)), ''), 'Active');
    SET @SearchTerm = NULLIF(LTRIM(RTRIM(@SearchTerm)), '');
    SET @PageNumber = CASE WHEN @PageNumber < 1 THEN 1 ELSE @PageNumber END;
    SET @PageSize = CASE WHEN @PageSize < 1 OR @PageSize > 100 THEN 20 ELSE @PageSize END;

    SELECT o.OrderID, o.OrderDate, o.TotalAmount, u.FullName AS CustomerName,
           cn.CityName, cn.AreaName, p.ProduceName, oi.QuantityKg,
           d.ReceiptCode, d.PickupStatus,
           COUNT(*) OVER() AS TotalRows
    FROM dbo.Orders o
    JOIN dbo.Users u ON u.UserID = o.CustomerID
    JOIN dbo.OrderItems oi ON oi.OrderID = o.OrderID
    JOIN dbo.Deliveries d ON d.OrderID = o.OrderID
    JOIN dbo.CityNodes cn ON cn.NodeID = o.NodeID
    JOIN dbo.Produce p ON p.ProduceID = oi.ProduceID
    JOIN dbo.Users manager ON manager.UserID = cn.ManagerID
    WHERE cn.ManagerID = @ManagerID
      AND cn.IsActive = 1
      AND manager.Role = 'NodeManager'
      AND manager.IsActive = 1
      AND (
          @Status = 'All'
          OR (@Status = 'Active' AND d.PickupStatus <> 'Cancelled')
          OR (@Status = 'ReadyForPickup' AND d.PickupStatus = 'ReadyForPickup')
          OR (@Status = 'Completed' AND d.PickupStatus = 'Collected')
          OR (@Status = 'Cancelled' AND d.PickupStatus = 'Cancelled')
      )
      AND (
          @SearchTerm IS NULL
          OR CONVERT(NVARCHAR(20), o.OrderID) LIKE N'%' + @SearchTerm + N'%'
          OR d.ReceiptCode LIKE N'%' + @SearchTerm + N'%'
          OR p.ProduceName LIKE N'%' + @SearchTerm + N'%'
          OR cn.CityName LIKE N'%' + @SearchTerm + N'%'
          OR cn.AreaName LIKE N'%' + @SearchTerm + N'%'
      )
    ORDER BY o.OrderDate DESC, o.OrderID DESC
    OFFSET (@PageNumber - 1) * @PageSize ROWS
    FETCH NEXT @PageSize ROWS ONLY;
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_SearchAdminOrders
    @Status NVARCHAR(30) = NULL,
    @SearchTerm NVARCHAR(120) = NULL,
    @PageNumber INT = 1,
    @PageSize INT = 20
AS
BEGIN
    SET NOCOUNT ON;
    SET @Status = COALESCE(NULLIF(LTRIM(RTRIM(@Status)), ''), 'Active');
    SET @SearchTerm = NULLIF(LTRIM(RTRIM(@SearchTerm)), '');
    SET @PageNumber = CASE WHEN @PageNumber < 1 THEN 1 ELSE @PageNumber END;
    SET @PageSize = CASE WHEN @PageSize < 1 OR @PageSize > 100 THEN 20 ELSE @PageSize END;

    SELECT o.OrderID, o.OrderDate, o.TotalAmount, u.FullName AS CustomerName,
           cn.CityName, cn.AreaName, p.ProduceName, oi.QuantityKg,
           d.ReceiptCode, d.PickupStatus,
           COUNT(*) OVER() AS TotalRows
    FROM dbo.Orders o
    JOIN dbo.Users u ON u.UserID = o.CustomerID
    JOIN dbo.OrderItems oi ON oi.OrderID = o.OrderID
    JOIN dbo.Deliveries d ON d.OrderID = o.OrderID
    JOIN dbo.CityNodes cn ON cn.NodeID = o.NodeID
    JOIN dbo.Produce p ON p.ProduceID = oi.ProduceID
    WHERE (
          @Status = 'All'
          OR (@Status = 'Active' AND d.PickupStatus <> 'Cancelled')
          OR (@Status = 'ReadyForPickup' AND d.PickupStatus = 'ReadyForPickup')
          OR (@Status = 'Completed' AND d.PickupStatus = 'Collected')
          OR (@Status = 'Cancelled' AND d.PickupStatus = 'Cancelled')
      )
      AND (
          @SearchTerm IS NULL
          OR CONVERT(NVARCHAR(20), o.OrderID) LIKE N'%' + @SearchTerm + N'%'
          OR d.ReceiptCode LIKE N'%' + @SearchTerm + N'%'
          OR p.ProduceName LIKE N'%' + @SearchTerm + N'%'
          OR cn.CityName LIKE N'%' + @SearchTerm + N'%'
          OR cn.AreaName LIKE N'%' + @SearchTerm + N'%'
          OR u.FullName LIKE N'%' + @SearchTerm + N'%'
      )
    ORDER BY o.OrderDate DESC, o.OrderID DESC
    OFFSET (@PageNumber - 1) * @PageSize ROWS
    FETCH NEXT @PageSize ROWS ONLY;
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_SearchManagedHubs
    @SearchTerm NVARCHAR(120) = NULL,
    @PageNumber INT = 1,
    @PageSize INT = 20
AS
BEGIN
    SET NOCOUNT ON;
    SET @SearchTerm = NULLIF(LTRIM(RTRIM(@SearchTerm)), '');
    SET @PageNumber = CASE WHEN @PageNumber < 1 THEN 1 ELSE @PageNumber END;
    SET @PageSize = CASE WHEN @PageSize < 1 OR @PageSize > 100 THEN 20 ELSE @PageSize END;

    SELECT cn.NodeID, cn.CityName, cn.AreaName,
           CONVERT(VARCHAR(5), cn.OpenTime, 108) AS OpenTime,
           CONVERT(VARCHAR(5), cn.CloseTime, 108) AS CloseTime,
           cn.DaysOpen, u.FullName AS ManagerName, cn.IsActive,
           COUNT(*) OVER() AS TotalRows
    FROM dbo.CityNodes cn
    LEFT JOIN dbo.Users u ON u.UserID = cn.ManagerID
    WHERE @SearchTerm IS NULL
       OR cn.CityName LIKE N'%' + @SearchTerm + N'%'
       OR cn.AreaName LIKE N'%' + @SearchTerm + N'%'
       OR u.FullName LIKE N'%' + @SearchTerm + N'%'
       OR (cn.IsActive = 1 AND 'Active' LIKE N'%' + @SearchTerm + N'%')
       OR (cn.IsActive = 0 AND 'Inactive' LIKE N'%' + @SearchTerm + N'%')
    ORDER BY cn.CityName, cn.AreaName
    OFFSET (@PageNumber - 1) * @PageSize ROWS
    FETCH NEXT @PageSize ROWS ONLY;
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_SearchManagedProduce
    @SearchTerm NVARCHAR(120) = NULL,
    @PageNumber INT = 1,
    @PageSize INT = 20
AS
BEGIN
    SET NOCOUNT ON;
    SET @SearchTerm = NULLIF(LTRIM(RTRIM(@SearchTerm)), '');
    SET @PageNumber = CASE WHEN @PageNumber < 1 THEN 1 ELSE @PageNumber END;
    SET @PageSize = CASE WHEN @PageSize < 1 OR @PageSize > 100 THEN 20 ELSE @PageSize END;

    SELECT p.ProduceID, p.ProduceName, p.CategoryID, c.CategoryName,
           p.Description, p.ImageUrl, p.IsActive,
           pp.FarmPricePerKg, pp.RetailPricePerKg,
           COUNT(*) OVER() AS TotalRows
    FROM dbo.Produce p
    JOIN dbo.Categories c ON c.CategoryID = p.CategoryID
    LEFT JOIN dbo.ProducePrices pp
      ON pp.ProduceID = p.ProduceID AND pp.IsCurrent = 1
    WHERE @SearchTerm IS NULL
       OR p.ProduceName LIKE N'%' + @SearchTerm + N'%'
       OR c.CategoryName LIKE N'%' + @SearchTerm + N'%'
       OR (p.IsActive = 1 AND 'Active' LIKE N'%' + @SearchTerm + N'%')
       OR (p.IsActive = 0 AND 'Inactive' LIKE N'%' + @SearchTerm + N'%')
    ORDER BY c.CategoryName, p.ProduceName
    OFFSET (@PageNumber - 1) * @PageSize ROWS
    FETCH NEXT @PageSize ROWS ONLY;
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_SearchManagedUsers
    @SearchTerm NVARCHAR(120) = NULL,
    @PageNumber INT = 1,
    @PageSize INT = 20,
    @FarmerApprovalStatus NVARCHAR(20) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET @SearchTerm = NULLIF(LTRIM(RTRIM(@SearchTerm)), '');
    SET @PageNumber = CASE WHEN @PageNumber < 1 THEN 1 ELSE @PageNumber END;
    SET @PageSize = CASE WHEN @PageSize < 1 OR @PageSize > 100 THEN 20 ELSE @PageSize END;

    SELECT u.UserID, u.FullName, u.Email, u.Phone, u.Role, u.CityArea,
           u.IsActive, u.FarmerApprovalStatus,
           fd.FarmLocation, fd.ProduceTypes, fd.YearsFarmingExperience,
           cn.AreaName AS HubName,
           COUNT(*) OVER() AS TotalRows
    FROM dbo.Users u
    LEFT JOIN dbo.CityNodes cn ON cn.CityName + ' - ' + cn.AreaName = u.CityArea
    LEFT JOIN dbo.FarmerDetails fd ON fd.UserID = u.UserID
    WHERE (
          @SearchTerm IS NULL
          OR u.FullName LIKE N'%' + @SearchTerm + N'%'
          OR u.Email LIKE N'%' + @SearchTerm + N'%'
          OR u.Role LIKE N'%' + @SearchTerm + N'%'
          OR u.CityArea LIKE N'%' + @SearchTerm + N'%'
          OR u.FarmerApprovalStatus LIKE N'%' + @SearchTerm + N'%'
          OR (u.IsActive = 1 AND 'Active' LIKE N'%' + @SearchTerm + N'%')
          OR (u.IsActive = 0 AND 'Inactive' LIKE N'%' + @SearchTerm + N'%')
      )
      AND (@FarmerApprovalStatus IS NULL OR
           (u.Role = 'Zameendar' AND u.FarmerApprovalStatus = @FarmerApprovalStatus))
    ORDER BY u.FullName
    OFFSET (@PageNumber - 1) * @PageSize ROWS
    FETCH NEXT @PageSize ROWS ONLY;
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_SubmitProductRequest
    @FarmerID INT,
    @ProduceName NVARCHAR(80),
    @CategoryID INT,
    @ImageUrl NVARCHAR(300),
    @Description NVARCHAR(500),
    @FarmPricePerKg DECIMAL(10, 2),
    @RetailPricePerKg DECIMAL(10, 2)
AS
BEGIN
    SET NOCOUNT ON;

    BEGIN TRY
        BEGIN TRANSACTION;

        DECLARE @PendingCount INT;
        SELECT @PendingCount = COUNT(*)
        FROM dbo.ProductRequests WITH (UPDLOCK, HOLDLOCK)
        WHERE FarmerID = @FarmerID AND Status = 'Pending';

        IF @PendingCount >= 5
            RAISERROR('You can have up to 5 pending produce requests at a time.', 16, 1);

        INSERT INTO dbo.ProductRequests
            (FarmerID, ProduceName, CategoryID, ImageUrl, Description,
             FarmPricePerKg, RetailPricePerKg)
        VALUES
            (@FarmerID, @ProduceName, @CategoryID, @ImageUrl, @Description,
             @FarmPricePerKg, @RetailPricePerKg);

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_ReviewProductRequest
    @RequestID INT,
    @AdminID INT,
    @Approve BIT,
    @AdminNote NVARCHAR(300)
AS
BEGIN
    SET NOCOUNT ON;

    BEGIN TRY
        BEGIN TRANSACTION;

        DECLARE @ProduceName NVARCHAR(80);
        DECLARE @CategoryID INT;
        DECLARE @ImageUrl NVARCHAR(300);
        DECLARE @Description NVARCHAR(500);
        DECLARE @FarmPricePerKg DECIMAL(10, 2);
        DECLARE @RetailPricePerKg DECIMAL(10, 2);

        SELECT @ProduceName = ProduceName,
               @CategoryID = CategoryID,
               @ImageUrl = ImageUrl,
               @Description = Description,
               @FarmPricePerKg = FarmPricePerKg,
               @RetailPricePerKg = RetailPricePerKg
        FROM dbo.ProductRequests WITH (UPDLOCK, HOLDLOCK)
        WHERE RequestID = @RequestID AND Status = 'Pending';

        IF @ProduceName IS NULL
            RAISERROR('Pending produce request was not found.', 16, 1);

        IF @Approve = 1
        BEGIN
            IF EXISTS (
                SELECT 1 FROM dbo.Produce
                WHERE LOWER(ProduceName) = LOWER(@ProduceName)
            )
                RAISERROR('A produce item with this name already exists.', 16, 1);

            INSERT INTO dbo.Produce (CategoryID, ProduceName, Unit, ImageUrl, Description)
            VALUES (@CategoryID, @ProduceName, 'Kg', @ImageUrl, @Description);

            DECLARE @NewProduceID INT = CONVERT(INT, SCOPE_IDENTITY());
            INSERT INTO dbo.ProducePrices (ProduceID, FarmPricePerKg, RetailPricePerKg, IsCurrent)
            VALUES (@NewProduceID, @FarmPricePerKg, @RetailPricePerKg, 1);

            INSERT INTO dbo.NodeInventory (NodeID, ProduceID, AvailableKg)
            SELECT n.NodeID, @NewProduceID, 0
            FROM dbo.CityNodes n
            WHERE n.IsActive = 1
              AND NOT EXISTS (
                  SELECT 1 FROM dbo.NodeInventory ni
                  WHERE ni.NodeID = n.NodeID AND ni.ProduceID = @NewProduceID
              );
        END;

        UPDATE dbo.ProductRequests
        SET Status = CASE WHEN @Approve = 1 THEN 'Approved' ELSE 'Rejected' END,
            AdminNote = LTRIM(RTRIM(@AdminNote)),
            ReviewedBy = @AdminID,
            ReviewedAt = GETDATE()
        WHERE RequestID = @RequestID AND Status = 'Pending';

        IF @@ROWCOUNT <> 1
            RAISERROR('The request has already been reviewed.', 16, 1);

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_CreateAnnouncement
    @Title NVARCHAR(100),
    @MessageText NVARCHAR(1000),
    @Audience NVARCHAR(20),
    @CreatedBy INT
AS
BEGIN
    SET NOCOUNT ON;

    INSERT INTO dbo.Announcements (Title, MessageText, Audience, CreatedBy)
    VALUES (LTRIM(RTRIM(@Title)), LTRIM(RTRIM(@MessageText)), @Audience, @CreatedBy);
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_UpdateUserProfile
    @UserID INT,
    @FullName NVARCHAR(100),
    @Phone NVARCHAR(20),
    @CityArea NVARCHAR(100)
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE dbo.Users
    SET FullName = LTRIM(RTRIM(@FullName)),
        Phone = LTRIM(RTRIM(@Phone)),
        CityArea = LTRIM(RTRIM(@CityArea))
    WHERE UserID = @UserID;
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_ApproveBatch
    @BatchID INT,
    @ManagerID INT
AS
BEGIN
    SET NOCOUNT ON;

    BEGIN TRY
        BEGIN TRANSACTION;

        DECLARE @NodeID INT;
        DECLARE @ProduceID INT;
        DECLARE @Kg DECIMAL(10, 2);
        DECLARE @Status NVARCHAR(20);

        SELECT @NodeID = NodeID,
               @ProduceID = ProduceID,
               @Kg = SuppliedKg,
               @Status = Status
        FROM dbo.SupplyBatches WITH (UPDLOCK, HOLDLOCK)
        WHERE BatchID = @BatchID AND IsActive = 1;

        IF @Status IS NULL
            RAISERROR('Active batch was not found.', 16, 1);

        IF @Status <> 'Pending'
            RAISERROR('Batch already processed.', 16, 1);

        IF NOT EXISTS (
            SELECT 1
            FROM dbo.CityNodes n
            JOIN dbo.Users u ON u.UserID = n.ManagerID
            WHERE n.NodeID = @NodeID
              AND n.ManagerID = @ManagerID
              AND n.IsActive = 1
              AND u.Role = 'NodeManager'
              AND u.IsActive = 1
        )
            RAISERROR('You can only approve batches for your active hub.', 16, 1);

        UPDATE dbo.SupplyBatches
        SET Status = 'Received'
        WHERE BatchID = @BatchID AND Status = 'Pending' AND IsActive = 1;

        IF @@ROWCOUNT <> 1
            RAISERROR('Batch already processed.', 16, 1);

        IF EXISTS (
            SELECT 1 FROM dbo.NodeInventory WITH (UPDLOCK, HOLDLOCK)
            WHERE NodeID = @NodeID AND ProduceID = @ProduceID
        )
            UPDATE dbo.NodeInventory
            SET AvailableKg = AvailableKg + @Kg
            WHERE NodeID = @NodeID AND ProduceID = @ProduceID;
        ELSE
            INSERT INTO dbo.NodeInventory (NodeID, ProduceID, AvailableKg)
            VALUES (@NodeID, @ProduceID, @Kg);

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_ExpireOldBatches
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE dbo.SupplyBatches
    SET Status = 'Expired'
    WHERE Status = 'Pending'
      AND ExpiryDate < CONVERT(DATE, GETDATE());
END;
GO

IF OBJECT_ID('dbo.ProductRequests', 'U') IS NOT NULL
   AND NOT EXISTS (
       SELECT 1
       FROM sys.check_constraints
       WHERE parent_object_id = OBJECT_ID('dbo.ProductRequests')
         AND definition LIKE '%Cancelled%'
   )
BEGIN
    DECLARE @ProductRequestStatusConstraint SYSNAME;
    DECLARE @DropProductRequestStatusSql NVARCHAR(300);

    SELECT TOP (1) @ProductRequestStatusConstraint = name
    FROM sys.check_constraints
    WHERE parent_object_id = OBJECT_ID('dbo.ProductRequests')
      AND definition LIKE '%Pending%'
      AND definition LIKE '%Approved%'
      AND definition LIKE '%Rejected%';

    IF @ProductRequestStatusConstraint IS NOT NULL
    BEGIN
        SET @DropProductRequestStatusSql =
            N'ALTER TABLE dbo.ProductRequests DROP CONSTRAINT '
            + QUOTENAME(@ProductRequestStatusConstraint);
        EXEC sys.sp_executesql @DropProductRequestStatusSql;
    END;

    ALTER TABLE dbo.ProductRequests
        ADD CONSTRAINT CK_ProductRequests_Status
        CHECK (Status IN ('Pending', 'Approved', 'Rejected', 'Cancelled'));
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_DeleteSupplyBatch
    @BatchID INT,
    @ZameendarID INT
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @Status NVARCHAR(20);
    SELECT @Status = Status
    FROM dbo.SupplyBatches WITH (UPDLOCK, HOLDLOCK)
    WHERE BatchID = @BatchID
      AND ZameendarID = @ZameendarID
      AND IsActive = 1;

    IF @Status IS NULL
    BEGIN
        RAISERROR('The batch was not found for this farmer.', 16, 1);
        RETURN;
    END;

    IF @Status <> 'Pending'
    BEGIN
        RAISERROR('Only pending batches can be deleted.', 16, 1);
        RETURN;
    END;

    UPDATE dbo.SupplyBatches
    SET IsActive = 0
    WHERE BatchID = @BatchID
      AND ZameendarID = @ZameendarID
      AND Status = 'Pending'
      AND IsActive = 1;

    IF @@ROWCOUNT <> 1
    BEGIN
        RAISERROR('The batch status changed. Refresh and try again.', 16, 1);
        RETURN;
    END;
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_CancelProductRequest
    @RequestID INT,
    @FarmerID INT
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @Status NVARCHAR(20);
    SELECT @Status = Status
    FROM dbo.ProductRequests WITH (UPDLOCK, HOLDLOCK)
    WHERE RequestID = @RequestID AND FarmerID = @FarmerID;

    IF @Status IS NULL
    BEGIN
        RAISERROR('The produce request was not found for this farmer.', 16, 1);
        RETURN;
    END;

    IF @Status <> 'Pending'
    BEGIN
        RAISERROR('Only pending produce requests can be cancelled.', 16, 1);
        RETURN;
    END;

    UPDATE dbo.ProductRequests
    SET Status = 'Cancelled'
    WHERE RequestID = @RequestID
      AND FarmerID = @FarmerID
      AND Status = 'Pending';

    IF @@ROWCOUNT <> 1
    BEGIN
        RAISERROR('The request status changed. Refresh and try again.', 16, 1);
        RETURN;
    END;
END;
GO

CREATE OR ALTER TRIGGER dbo.trg_DeductStock
ON dbo.OrderItems
AFTER INSERT
AS
BEGIN
    SET NOCOUNT ON;

    BEGIN TRY
        EXEC sys.sp_set_session_context
            @key = N'MandiDirect_OrderStockUpdate',
            @value = 1;

        UPDATE ni
        SET ni.AvailableKg = ni.AvailableKg - i.QuantityKg
        FROM dbo.NodeInventory ni
        JOIN dbo.Orders o ON o.NodeID = ni.NodeID
        JOIN inserted i ON i.OrderID = o.OrderID AND i.ProduceID = ni.ProduceID;

        EXEC sys.sp_set_session_context
            @key = N'MandiDirect_OrderStockUpdate',
            @value = NULL;
    END TRY
    BEGIN CATCH
        EXEC sys.sp_set_session_context
            @key = N'MandiDirect_OrderStockUpdate',
            @value = NULL;
        THROW;
    END CATCH;
END;
GO

CREATE OR ALTER TRIGGER dbo.trg_LowStockAlert
ON dbo.NodeInventory
AFTER UPDATE
AS
BEGIN
    SET NOCOUNT ON;

    INSERT INTO dbo.InventoryAlerts (NodeID, ProduceID, Message)
    SELECT i.NodeID,
           i.ProduceID,
           'Low stock at Node #' + CAST(i.NodeID AS VARCHAR(10)) + ': '
               + CAST(i.AvailableKg AS VARCHAR(20)) + ' Kg remaining'
    FROM inserted i
    JOIN deleted d ON d.InventoryID = i.InventoryID
    WHERE i.AvailableKg <= 15
      AND d.AvailableKg > 15
      AND i.AvailableKg < d.AvailableKg
      AND TRY_CONVERT(INT, SESSION_CONTEXT(N'MandiDirect_OrderStockUpdate')) = 1;
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_CancelOrder
    @OrderID INT,
    @CustomerID INT = NULL
AS
BEGIN
    SET NOCOUNT ON;

    BEGIN TRY
        BEGIN TRANSACTION;

        DECLARE @NodeID INT;
        DECLARE @PickupStatus NVARCHAR(20);
        DECLARE @PaymentStatus NVARCHAR(20);

        SELECT @NodeID = o.NodeID,
               @PickupStatus = d.PickupStatus
        FROM dbo.Orders o WITH (UPDLOCK, HOLDLOCK)
        JOIN dbo.Deliveries d WITH (UPDLOCK, HOLDLOCK) ON d.OrderID = o.OrderID
        WHERE o.OrderID = @OrderID
          AND (@CustomerID IS NULL OR o.CustomerID = @CustomerID);

        IF @PickupStatus IS NULL
            RAISERROR('Order was not found.', 16, 1);

        IF @PickupStatus <> 'ReadyForPickup'
            RAISERROR('This order can no longer be cancelled.', 16, 1);

        SELECT @PaymentStatus = PaymentStatus
        FROM dbo.Payments WITH (UPDLOCK, HOLDLOCK)
        WHERE OrderID = @OrderID;

        IF @PaymentStatus IS NULL OR @PaymentStatus <> 'Paid'
            RAISERROR('The order payment cannot be refunded.', 16, 1);

        IF NOT EXISTS (SELECT 1 FROM dbo.OrderItems WHERE OrderID = @OrderID)
            RAISERROR('Order details were not found.', 16, 1);

        IF EXISTS (
            SELECT 1
            FROM dbo.OrderItems oi
            LEFT JOIN dbo.NodeInventory ni
              ON ni.NodeID = @NodeID
             AND ni.ProduceID = oi.ProduceID
            WHERE oi.OrderID = @OrderID
              AND ni.InventoryID IS NULL
        )
            RAISERROR('Order stock could not be restored.', 16, 1);

        UPDATE ni
        SET AvailableKg = ni.AvailableKg + oi.QuantityKg
        FROM dbo.NodeInventory ni WITH (UPDLOCK, HOLDLOCK)
        JOIN dbo.OrderItems oi ON oi.ProduceID = ni.ProduceID
        WHERE ni.NodeID = @NodeID
          AND oi.OrderID = @OrderID;

        IF @@ROWCOUNT <> (SELECT COUNT(*) FROM dbo.OrderItems WHERE OrderID = @OrderID)
            RAISERROR('Order stock could not be restored.', 16, 1);

        UPDATE dbo.Deliveries
        SET PickupStatus = 'Cancelled',
            CollectedAt = NULL
        WHERE OrderID = @OrderID
          AND PickupStatus = 'ReadyForPickup';

        IF @@ROWCOUNT <> 1
            RAISERROR('The order status changed; refresh and try again.', 16, 1);

        UPDATE dbo.Payments
        SET PaymentStatus = 'Refunded'
        WHERE OrderID = @OrderID
          AND PaymentStatus = 'Paid';

        IF @@ROWCOUNT <> 1
            RAISERROR('The order payment could not be refunded.', 16, 1);

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_PlaceOrder
    @CustomerID INT,
    @NodeID INT,
    @ProduceID INT,
    @QuantityKg DECIMAL(10, 2),
    @PaymentMethod NVARCHAR(30),
    @NewOrderID INT OUTPUT,
    @GeneratedCode NVARCHAR(10) OUTPUT
AS
BEGIN
    SET NOCOUNT ON;

    BEGIN TRY
        IF @QuantityKg IS NULL OR @QuantityKg <= 0
            RAISERROR('Order quantity must be greater than zero.', 16, 1);

        BEGIN TRANSACTION;

        DECLARE @Stock DECIMAL(10, 2);
        DECLARE @Price DECIMAL(10, 2);
        DECLARE @FarmPrice DECIMAL(10, 2);
        DECLARE @Total DECIMAL(10, 2);

        IF NOT EXISTS (
            SELECT 1 FROM dbo.Users WITH (UPDLOCK, HOLDLOCK)
            WHERE UserID = @CustomerID
              AND Role = 'Customer'
              AND IsActive = 1
        )
            RAISERROR('Only active Customer accounts can place orders.', 16, 1);

        IF NOT EXISTS (
            SELECT 1 FROM dbo.CityNodes WITH (UPDLOCK, HOLDLOCK)
            WHERE NodeID = @NodeID AND IsActive = 1
        )
            RAISERROR('The selected hub is inactive.', 16, 1);

        IF NOT EXISTS (
            SELECT 1 FROM dbo.Produce WITH (UPDLOCK, HOLDLOCK)
            WHERE ProduceID = @ProduceID AND IsActive = 1
        )
            RAISERROR('The selected produce is inactive.', 16, 1);

        SELECT @Stock = AvailableKg
        FROM dbo.NodeInventory WITH (UPDLOCK, HOLDLOCK)
        WHERE NodeID = @NodeID AND ProduceID = @ProduceID;

        IF @Stock IS NULL OR @Stock < @QuantityKg
            RAISERROR('Not enough stock available at this city node.', 16, 1);

        SELECT @FarmPrice = FarmPricePerKg,
               @Price = RetailPricePerKg
        FROM dbo.ProducePrices WITH (UPDLOCK, HOLDLOCK)
        WHERE ProduceID = @ProduceID AND IsCurrent = 1;

        IF @Price IS NULL OR @FarmPrice IS NULL
            RAISERROR('The selected produce has no current price.', 16, 1);

        SET @Total = @Price * @QuantityKg;
        SET @GeneratedCode = UPPER(LEFT(REPLACE(CAST(NEWID() AS VARCHAR(36)), '-', ''), 6));

        INSERT INTO dbo.Orders (CustomerID, NodeID, TotalAmount)
        VALUES (@CustomerID, @NodeID, @Total);
        SET @NewOrderID = CONVERT(INT, SCOPE_IDENTITY());

        INSERT INTO dbo.OrderItems (OrderID, ProduceID, QuantityKg, UnitPrice, UnitFarmPrice)
        VALUES (@NewOrderID, @ProduceID, @QuantityKg, @Price, @FarmPrice);

        INSERT INTO dbo.Payments (OrderID, AmountPaid, PaymentMethod)
        VALUES (@NewOrderID, @Total, @PaymentMethod);

        INSERT INTO dbo.Deliveries (OrderID, ReceiptCode, PickupStatus)
        VALUES (@NewOrderID, @GeneratedCode, 'ReadyForPickup');

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_BackfillNodeInventory
AS
BEGIN
    SET NOCOUNT ON;

    INSERT INTO dbo.NodeInventory (NodeID, ProduceID, AvailableKg)
    SELECT n.NodeID, p.ProduceID, 0
    FROM dbo.CityNodes n
    CROSS JOIN dbo.Produce p
    WHERE n.IsActive = 1
      AND p.IsActive = 1
      AND NOT EXISTS (
          SELECT 1
          FROM dbo.NodeInventory ni
          WHERE ni.NodeID = n.NodeID AND ni.ProduceID = p.ProduceID
      );
END;
GO

EXEC dbo.sp_BackfillNodeInventory;
GO

CREATE OR ALTER PROCEDURE dbo.sp_VerifyReceipt
    @ReceiptCode NVARCHAR(10),
    @NodeID INT,
    @ManagerID INT
AS
BEGIN
    SET NOCOUNT ON;

    IF NOT EXISTS (
        SELECT 1
        FROM dbo.CityNodes n
        JOIN dbo.Users u ON u.UserID = n.ManagerID
        WHERE n.NodeID = @NodeID
          AND n.ManagerID = @ManagerID
          AND n.IsActive = 1
          AND u.Role = 'NodeManager'
          AND u.IsActive = 1
    )
    BEGIN
        RAISERROR('You can only verify receipts for your active hub.', 16, 1);
        RETURN;
    END;

    DECLARE @OrderID INT;
    DECLARE @Status NVARCHAR(20);

    SELECT @OrderID = d.OrderID, @Status = d.PickupStatus
    FROM dbo.Deliveries d
    JOIN dbo.Orders o ON o.OrderID = d.OrderID
    WHERE d.ReceiptCode = @ReceiptCode AND o.NodeID = @NodeID;

    IF @OrderID IS NULL
    BEGIN
        RAISERROR('Invalid receipt code for this city node.', 16, 1);
        RETURN;
    END;

    IF @Status = 'Collected'
    BEGIN
        RAISERROR('This order has already been collected.', 16, 1);
        RETURN;
    END;

    IF @Status = 'Cancelled'
    BEGIN
        RAISERROR('This order was cancelled.', 16, 1);
        RETURN;
    END;

    UPDATE dbo.Deliveries
    SET PickupStatus = 'Collected', CollectedAt = GETDATE()
    WHERE OrderID = @OrderID;
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_AddDemoOrder
    @CustomerID INT,
    @NodeID INT,
    @ProduceID INT,
    @QuantityKg DECIMAL(10, 2),
    @ReceiptCode NVARCHAR(10),
    @PickupStatus NVARCHAR(20)
AS
BEGIN
    SET NOCOUNT ON;

    IF @QuantityKg <= 0
       OR NULLIF(LTRIM(RTRIM(@ReceiptCode)), '') IS NULL
       OR @PickupStatus IS NULL
       OR @PickupStatus NOT IN ('ReadyForPickup', 'Collected', 'Cancelled')
    BEGIN
        RAISERROR('Enter valid demo order details.', 16, 1);
        RETURN;
    END;

    IF EXISTS (SELECT 1 FROM dbo.Deliveries WHERE ReceiptCode = @ReceiptCode)
        RETURN;

    BEGIN TRY
        BEGIN TRANSACTION;

        IF EXISTS (
            SELECT 1 FROM dbo.Deliveries WITH (UPDLOCK, HOLDLOCK)
            WHERE ReceiptCode = @ReceiptCode
        )
        BEGIN
            COMMIT TRANSACTION;
            RETURN;
        END;

        DECLARE @Stock DECIMAL(10, 2);
        DECLARE @Price DECIMAL(10, 2);
        DECLARE @FarmPrice DECIMAL(10, 2);
        DECLARE @OrderID INT;
        DECLARE @ManagerID INT;

        SELECT @Stock = AvailableKg
        FROM dbo.NodeInventory WITH (UPDLOCK, HOLDLOCK)
        WHERE NodeID = @NodeID AND ProduceID = @ProduceID;

        IF @Stock IS NULL OR @Stock < @QuantityKg
            RAISERROR('Demo order needs more stock at its hub.', 16, 1);

        SELECT @FarmPrice = FarmPricePerKg,
               @Price = RetailPricePerKg
        FROM dbo.ProducePrices
        WHERE ProduceID = @ProduceID AND IsCurrent = 1;

        IF @Price IS NULL OR @FarmPrice IS NULL
            RAISERROR('Demo order produce needs a current price.', 16, 1);

        INSERT INTO dbo.Orders (CustomerID, NodeID, TotalAmount)
        VALUES (@CustomerID, @NodeID, @Price * @QuantityKg);
        SET @OrderID = CONVERT(INT, SCOPE_IDENTITY());

        INSERT INTO dbo.OrderItems (OrderID, ProduceID, QuantityKg, UnitPrice, UnitFarmPrice)
        VALUES (@OrderID, @ProduceID, @QuantityKg, @Price, @FarmPrice);

        INSERT INTO dbo.Payments (OrderID, AmountPaid, PaymentMethod)
        VALUES (@OrderID, @Price * @QuantityKg, 'Card');

        INSERT INTO dbo.Deliveries (OrderID, ReceiptCode, PickupStatus)
        VALUES (@OrderID, @ReceiptCode, 'ReadyForPickup');

        IF @PickupStatus = 'Collected'
        BEGIN
            SELECT @ManagerID = ManagerID FROM dbo.CityNodes WHERE NodeID = @NodeID;
            EXEC dbo.sp_VerifyReceipt
                @ReceiptCode = @ReceiptCode,
                @NodeID = @NodeID,
                @ManagerID = @ManagerID;
        END;
        ELSE IF @PickupStatus = 'Cancelled'
        BEGIN
            EXEC dbo.sp_CancelOrder
                @OrderID = @OrderID,
                @CustomerID = @CustomerID;
        END;

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_SeedDemoData
AS
BEGIN
    SET NOCOUNT ON;

DECLARE @DemoCustomerID INT;
DECLARE @DemoFarmerID INT;
DECLARE @DemoAdminID INT;
DECLARE @ModelTownManagerID INT;
DECLARE @JoharTownManagerID INT;
DECLARE @FaisalTownManagerID INT;
DECLARE @ModelTownNodeID INT;
DECLARE @JoharTownNodeID INT;
DECLARE @FaisalTownNodeID INT;
DECLARE @PotatoesID INT;
DECLARE @SpinachID INT;
DECLARE @RootCategoryID INT;
DECLARE @LeafyCategoryID INT;
DECLARE @FruitCategoryID INT;
DECLARE @DemoPasswordHash NVARCHAR(256) =
    'AQAAAAIAAYagAAAAEGKXoGhK8nupY1XsBbUOROO72mhOc5jsWxSCQomRwj37vDtaDFxMS8QhUAhL8vm68w==';

IF NOT EXISTS (
    SELECT 1 FROM dbo.Users WHERE LOWER(Email) = 'manager@mandi.com'
)
    INSERT INTO dbo.Users
        (FullName, Email, Password, Phone, Role, CityArea)
    VALUES
        ('Bilal NodeManager', 'manager@mandi.com', @DemoPasswordHash, '03003333333',
         'NodeManager', 'Lahore - Model Town Hub');

IF NOT EXISTS (
    SELECT 1 FROM dbo.Users WHERE LOWER(Email) = 'manager2@mandi.com'
)
    INSERT INTO dbo.Users
        (FullName, Email, Password, Phone, Role, CityArea)
    VALUES
        ('Johar Town Manager', 'manager2@mandi.com', @DemoPasswordHash, '03110000002',
         'NodeManager', 'Lahore - Johar Town Hub');

IF NOT EXISTS (
    SELECT 1 FROM dbo.Users WHERE LOWER(Email) = 'manager3@mandi.com'
)
    INSERT INTO dbo.Users
        (FullName, Email, Password, Phone, Role, CityArea)
    VALUES
        ('Faisal Town Manager', 'manager3@mandi.com', @DemoPasswordHash, '03110000003',
         'NodeManager', 'Lahore - Faisal Town');

SELECT @ModelTownManagerID = UserID
FROM dbo.Users
WHERE LOWER(Email) = 'manager@mandi.com' AND Role = 'NodeManager' AND IsActive = 1;
SELECT @JoharTownManagerID = UserID
FROM dbo.Users
WHERE LOWER(Email) = 'manager2@mandi.com' AND Role = 'NodeManager' AND IsActive = 1;
SELECT @FaisalTownManagerID = UserID
FROM dbo.Users
WHERE LOWER(Email) = 'manager3@mandi.com' AND Role = 'NodeManager' AND IsActive = 1;

IF @ModelTownManagerID IS NULL OR @JoharTownManagerID IS NULL OR @FaisalTownManagerID IS NULL
    THROW 50011, 'The three demo Node Manager accounts must be active NodeManager users.', 1;

UPDATE dbo.CityNodes
SET ManagerID = NULL
WHERE CityName = 'Lahore'
  AND AreaName IN (
      'Wapda Town', 'Ameer Chowk', 'UET Station', 'Valencia Town', 'Lake City',
      'Akbar Chowk', 'Ali Town', 'Railway Station', 'Anarkali', 'GPO', 'Sabza Zar'
  )
  AND ManagerID = @ModelTownManagerID;

UPDATE dbo.CityNodes
SET ManagerID = @ModelTownManagerID
WHERE CityName = 'Lahore' AND AreaName = 'Model Town Hub' AND IsActive = 1;
UPDATE dbo.CityNodes
SET ManagerID = @JoharTownManagerID
WHERE CityName = 'Lahore' AND AreaName = 'Johar Town Hub' AND IsActive = 1;
UPDATE dbo.CityNodes
SET ManagerID = @FaisalTownManagerID
WHERE CityName = 'Lahore' AND AreaName = 'Faisal Town' AND IsActive = 1;

SELECT @DemoCustomerID = UserID
FROM dbo.Users
WHERE Email = 'ali@mandi.com' AND Role = 'Customer' AND IsActive = 1;
SELECT @DemoFarmerID = UserID
FROM dbo.Users
WHERE Email = 'farmer@mandi.com' AND Role = 'Zameendar' AND IsActive = 1;
SELECT @DemoAdminID = UserID
FROM dbo.Users
WHERE Email = 'admin@mandi.com' AND Role = 'Admin' AND IsActive = 1;
SELECT @ModelTownNodeID = NodeID
FROM dbo.CityNodes
WHERE CityName = 'Lahore' AND AreaName = 'Model Town Hub' AND IsActive = 1;
SELECT @JoharTownNodeID = NodeID
FROM dbo.CityNodes
WHERE CityName = 'Lahore' AND AreaName = 'Johar Town Hub' AND IsActive = 1;
SELECT @FaisalTownNodeID = NodeID
FROM dbo.CityNodes
WHERE CityName = 'Lahore' AND AreaName = 'Faisal Town' AND IsActive = 1;
SELECT @PotatoesID = ProduceID FROM dbo.Produce WHERE ProduceName = 'Fresh Potatoes' AND IsActive = 1;
SELECT @SpinachID = ProduceID FROM dbo.Produce WHERE ProduceName = 'Organic Spinach' AND IsActive = 1;
SELECT @RootCategoryID = CategoryID FROM dbo.Categories WHERE CategoryName = 'Root Vegetables';
SELECT @LeafyCategoryID = CategoryID FROM dbo.Categories WHERE CategoryName = 'Leafy Vegetables';
SELECT @FruitCategoryID = CategoryID FROM dbo.Categories WHERE CategoryName = 'Seasonal Fruits';

IF @DemoCustomerID IS NULL OR @DemoFarmerID IS NULL OR @DemoAdminID IS NULL
   OR @ModelTownNodeID IS NULL OR @JoharTownNodeID IS NULL OR @FaisalTownNodeID IS NULL
   OR @PotatoesID IS NULL OR @SpinachID IS NULL
   OR @RootCategoryID IS NULL OR @LeafyCategoryID IS NULL OR @FruitCategoryID IS NULL
BEGIN
    THROW 50010, 'Demo seeds need the original demo accounts, three Lahore hubs, produce, and categories.', 1;
END;

DECLARE @DemoStockSeeds TABLE (
    NodeID INT NOT NULL,
    ProduceID INT NOT NULL,
    SuppliedKg DECIMAL(10, 2) NOT NULL,
    IsProcessed BIT NOT NULL DEFAULT 0
);
INSERT INTO @DemoStockSeeds (NodeID, ProduceID, SuppliedKg) VALUES
    (@ModelTownNodeID, @PotatoesID, 12.00),
    (@JoharTownNodeID, @PotatoesID, 12.00),
    (@FaisalTownNodeID, @PotatoesID, 12.00);

IF NOT EXISTS (
    SELECT 1 FROM dbo.NodeInventory
    WHERE NodeID = @ModelTownNodeID AND ProduceID = @SpinachID AND AvailableKg >= 4
)
    INSERT INTO @DemoStockSeeds (NodeID, ProduceID, SuppliedKg)
    VALUES (@ModelTownNodeID, @SpinachID, 8.00);

DECLARE @StockNodeID INT;
DECLARE @StockProduceID INT;
DECLARE @StockKg DECIMAL(10, 2);
DECLARE @StockBatchID INT;
DECLARE @StockBatchStatus NVARCHAR(20);
DECLARE @StockManagerID INT;
DECLARE @StockHarvestDate DATE = DATEADD(DAY, -2, CONVERT(DATE, GETDATE()));
DECLARE @StockExpiryDate DATE = DATEADD(DAY, 28, @StockHarvestDate);

WHILE EXISTS (SELECT 1 FROM @DemoStockSeeds WHERE IsProcessed = 0)
BEGIN
    SELECT TOP (1)
        @StockNodeID = NodeID,
        @StockProduceID = ProduceID,
        @StockKg = SuppliedKg
    FROM @DemoStockSeeds
    WHERE IsProcessed = 0
    ORDER BY NodeID, ProduceID;

    SET @StockBatchID = NULL;
    SET @StockBatchStatus = NULL;
    SET @StockManagerID = NULL;
    SELECT @StockManagerID = ManagerID
    FROM dbo.CityNodes
    WHERE NodeID = @StockNodeID;

    BEGIN TRY
        BEGIN TRANSACTION;

        IF NOT EXISTS (
            SELECT 1 FROM dbo.SupplyBatches
            WHERE ZameendarID = @DemoFarmerID
              AND NodeID = @StockNodeID
              AND ProduceID = @StockProduceID
              AND SuppliedKg = @StockKg
        )
        BEGIN
            INSERT INTO dbo.SupplyBatches
                (ZameendarID, NodeID, ProduceID, SuppliedKg, HarvestDate, ExpiryDate, Status)
            VALUES
                (@DemoFarmerID, @StockNodeID, @StockProduceID, @StockKg,
                 @StockHarvestDate, @StockExpiryDate, 'Pending');
        END;

        SELECT TOP (1)
            @StockBatchID = BatchID,
            @StockBatchStatus = Status
        FROM dbo.SupplyBatches
        WHERE ZameendarID = @DemoFarmerID
          AND NodeID = @StockNodeID
          AND ProduceID = @StockProduceID
          AND SuppliedKg = @StockKg
        ORDER BY BatchID;

        IF @StockBatchStatus = 'Pending'
            EXEC dbo.sp_ApproveBatch
                @BatchID = @StockBatchID,
                @ManagerID = @StockManagerID;

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;

    UPDATE @DemoStockSeeds
    SET IsProcessed = 1
    WHERE NodeID = @StockNodeID AND ProduceID = @StockProduceID;
END;

DECLARE @DemoOrders TABLE (
    ReceiptCode NVARCHAR(10) NOT NULL,
    NodeID INT NOT NULL,
    ProduceID INT NOT NULL,
    QuantityKg DECIMAL(10, 2) NOT NULL,
    PickupStatus NVARCHAR(20) NOT NULL,
    IsProcessed BIT NOT NULL DEFAULT 0
);
INSERT INTO @DemoOrders (ReceiptCode, NodeID, ProduceID, QuantityKg, PickupStatus) VALUES
    ('MDMO001', @ModelTownNodeID, @SpinachID, 4.00, 'ReadyForPickup'),
    ('MDMO002', @ModelTownNodeID, @PotatoesID, 3.00, 'Collected'),
    ('MDMO003', @ModelTownNodeID, @PotatoesID, 2.00, 'Cancelled'),
    ('MDMO004', @JoharTownNodeID, @PotatoesID, 4.00, 'ReadyForPickup'),
    ('MDMO005', @JoharTownNodeID, @PotatoesID, 3.00, 'Collected'),
    ('MDMO006', @JoharTownNodeID, @PotatoesID, 2.00, 'Cancelled'),
    ('MDMO007', @FaisalTownNodeID, @PotatoesID, 4.00, 'ReadyForPickup'),
    ('MDMO008', @FaisalTownNodeID, @PotatoesID, 3.00, 'Collected'),
    ('MDMO009', @FaisalTownNodeID, @PotatoesID, 2.00, 'Cancelled');

DECLARE @OrderReceiptCode NVARCHAR(10);
DECLARE @OrderNodeID INT;
DECLARE @OrderProduceID INT;
DECLARE @OrderQuantityKg DECIMAL(10, 2);
DECLARE @OrderStatus NVARCHAR(20);

WHILE EXISTS (SELECT 1 FROM @DemoOrders WHERE IsProcessed = 0)
BEGIN
    SELECT TOP (1)
        @OrderReceiptCode = ReceiptCode,
        @OrderNodeID = NodeID,
        @OrderProduceID = ProduceID,
        @OrderQuantityKg = QuantityKg,
        @OrderStatus = PickupStatus
    FROM @DemoOrders
    WHERE IsProcessed = 0
    ORDER BY ReceiptCode;

    EXEC dbo.sp_AddDemoOrder
        @CustomerID = @DemoCustomerID,
        @NodeID = @OrderNodeID,
        @ProduceID = @OrderProduceID,
        @QuantityKg = @OrderQuantityKg,
        @ReceiptCode = @OrderReceiptCode,
        @PickupStatus = @OrderStatus;

    UPDATE @DemoOrders
    SET IsProcessed = 1
    WHERE ReceiptCode = @OrderReceiptCode;
END;

IF NOT EXISTS (
    SELECT 1 FROM dbo.ProductRequests
    WHERE FarmerID = @DemoFarmerID AND ProduceName = 'Ruby Pomegranate'
)
    INSERT INTO dbo.ProductRequests
        (FarmerID, ProduceName, CategoryID, ImageUrl, Description, FarmPricePerKg, RetailPricePerKg)
    VALUES
        (@DemoFarmerID, 'Ruby Pomegranate', @FruitCategoryID, '/images/Pomegranate.jpg',
         'Demo seasonal fruit request.', 75.00, 110.00);

IF NOT EXISTS (
    SELECT 1 FROM dbo.ProductRequests
    WHERE FarmerID = @DemoFarmerID AND ProduceName = 'Fresh Mint'
)
    INSERT INTO dbo.ProductRequests
        (FarmerID, ProduceName, CategoryID, ImageUrl, Description, FarmPricePerKg, RetailPricePerKg)
    VALUES
        (@DemoFarmerID, 'Fresh Mint', @LeafyCategoryID, '/images/auth-bg.png',
         'Demo leafy herb request.', 20.00, 35.00);

IF NOT EXISTS (
    SELECT 1 FROM dbo.ProductRequests
    WHERE FarmerID = @DemoFarmerID AND ProduceName = 'Sweet Corn'
)
    INSERT INTO dbo.ProductRequests
        (FarmerID, ProduceName, CategoryID, ImageUrl, Description, FarmPricePerKg, RetailPricePerKg)
    VALUES
        (@DemoFarmerID, 'Sweet Corn', @RootCategoryID, '/images/auth-bg.png',
         'Demo seasonal vegetable request.', 45.00, 70.00);

IF NOT EXISTS (
    SELECT 1 FROM dbo.Announcements WHERE Title = 'Demo: Seasonal produce update'
)
    INSERT INTO dbo.Announcements (Title, MessageText, Audience, CreatedBy)
    VALUES ('Demo: Seasonal produce update',
            'Farmers can submit new seasonal produce for Admin review.',
            'Farmers', @DemoAdminID);

IF NOT EXISTS (
    SELECT 1 FROM dbo.Announcements WHERE Title = 'Demo: Hub pickup reminder'
)
    INSERT INTO dbo.Announcements (Title, MessageText, Audience, CreatedBy)
    VALUES ('Demo: Hub pickup reminder',
            'Customers should bring their receipt code when collecting an order.',
            'Customers', @DemoAdminID);

IF NOT EXISTS (
    SELECT 1 FROM dbo.InventoryAlerts
    WHERE Message = 'Demo low-stock alert: Organic Spinach at Model Town Hub is below 15 Kg.'
)
AND NOT EXISTS (SELECT 1 FROM dbo.InventoryAlerts WHERE IsRead = 0)
    INSERT INTO dbo.InventoryAlerts (NodeID, ProduceID, Message, IsRead)
    VALUES (@ModelTownNodeID, @SpinachID,
            'Demo low-stock alert: Organic Spinach at Model Town Hub is below 15 Kg.', 0);
END;
GO

DECLARE @SeedBatchHarvestDate DATE = DATEADD(DAY, -2, CONVERT(DATE, GETDATE()));
DECLARE @SeedBatchExpiryDate DATE = DATEADD(DAY, 28, @SeedBatchHarvestDate);

UPDATE sb
SET HarvestDate = @SeedBatchHarvestDate,
    ExpiryDate = @SeedBatchExpiryDate
FROM dbo.SupplyBatches sb
JOIN dbo.Users u ON u.UserID = sb.ZameendarID
JOIN dbo.Produce p ON p.ProduceID = sb.ProduceID
JOIN dbo.CityNodes cn ON cn.NodeID = sb.NodeID
WHERE LOWER(u.Email) = 'farmer@mandi.com'
  AND sb.HarvestDate = '2026-01-01'
  AND sb.ExpiryDate = '2099-12-31'
  AND sb.SuppliedKg IN (8.00, 12.00)
  AND p.ProduceName IN ('Fresh Potatoes', 'Organic Spinach')
  AND cn.CityName = 'Lahore'
  AND cn.AreaName IN ('Model Town Hub', 'Johar Town Hub', 'Faisal Town');
GO

EXEC dbo.sp_SeedDemoData;
GO

SET ANSI_NULLS ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET ARITHABORT ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET QUOTED_IDENTIFIER ON;
SET NUMERIC_ROUNDABORT OFF;
GO

IF NOT EXISTS (
    SELECT 1 FROM sys.indexes
    WHERE object_id = OBJECT_ID('dbo.CityNodes')
      AND name = 'UX_CityNodes_ActiveManager'
)
    CREATE UNIQUE INDEX UX_CityNodes_ActiveManager
        ON dbo.CityNodes (ManagerID)
        WHERE IsActive = 1 AND ManagerID IS NOT NULL;
GO

DECLARE @SecurityQuestionDefault sysname;
SELECT @SecurityQuestionDefault = dc.name
FROM sys.default_constraints dc
JOIN sys.columns c
  ON c.object_id = dc.parent_object_id
 AND c.column_id = dc.parent_column_id
WHERE dc.parent_object_id = OBJECT_ID('dbo.Users')
  AND c.name = 'SecurityQuestion';

IF @SecurityQuestionDefault IS NOT NULL
BEGIN
    DECLARE @DropSecurityQuestionDefaultSql NVARCHAR(MAX);
    SET @DropSecurityQuestionDefaultSql =
        N'ALTER TABLE dbo.Users DROP CONSTRAINT ' + QUOTENAME(@SecurityQuestionDefault) + N';';
    EXEC sys.sp_executesql @DropSecurityQuestionDefaultSql;
END;

IF COL_LENGTH('dbo.Users', 'SecurityQuestion') IS NOT NULL
    ALTER TABLE dbo.Users DROP COLUMN SecurityQuestion;
GO

DECLARE @SecurityAnswerDefault sysname;
SELECT @SecurityAnswerDefault = dc.name
FROM sys.default_constraints dc
JOIN sys.columns c
  ON c.object_id = dc.parent_object_id
 AND c.column_id = dc.parent_column_id
WHERE dc.parent_object_id = OBJECT_ID('dbo.Users')
  AND c.name = 'SecurityAnswer';

IF @SecurityAnswerDefault IS NOT NULL
BEGIN
    DECLARE @DropSecurityAnswerDefaultSql NVARCHAR(MAX);
    SET @DropSecurityAnswerDefaultSql =
        N'ALTER TABLE dbo.Users DROP CONSTRAINT ' + QUOTENAME(@SecurityAnswerDefault) + N';';
    EXEC sys.sp_executesql @DropSecurityAnswerDefaultSql;
END;

IF COL_LENGTH('dbo.Users', 'SecurityAnswer') IS NOT NULL
    ALTER TABLE dbo.Users DROP COLUMN SecurityAnswer;
GO
