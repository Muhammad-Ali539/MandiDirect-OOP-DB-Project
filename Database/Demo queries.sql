USE MandiDirectDB;
GO

-- A. Place an order. The trigger lowers stock. Roll back so the demo order is not kept.
DECLARE @CustomerID INT;
DECLARE @NodeID INT;
DECLARE @ProduceID INT;
DECLARE @StockBefore DECIMAL(10, 2);
DECLARE @StockAfterOrder DECIMAL(10, 2);
DECLARE @NewOrderID INT;
DECLARE @ReceiptCode NVARCHAR(10);

BEGIN TRY
    SELECT @CustomerID = UserID FROM dbo.Users WHERE Email = 'ali@mandi.com';
    SELECT @NodeID = NodeID FROM dbo.CityNodes
    WHERE CityName = 'Lahore' AND AreaName = 'Model Town Hub';
    SELECT @ProduceID = ProduceID FROM dbo.Produce WHERE ProduceName = 'Fresh Potatoes';
    SELECT @StockBefore = AvailableKg FROM dbo.NodeInventory
    WHERE NodeID = @NodeID AND ProduceID = @ProduceID;

    BEGIN TRANSACTION;
    EXEC dbo.sp_PlaceOrder
        @CustomerID = @CustomerID,
        @NodeID = @NodeID,
        @ProduceID = @ProduceID,
        @QuantityKg = 2.00,
        @PaymentMethod = 'Card',
        @NewOrderID = @NewOrderID OUTPUT,
        @GeneratedCode = @ReceiptCode OUTPUT;
    SELECT @StockAfterOrder = AvailableKg FROM dbo.NodeInventory
    WHERE NodeID = @NodeID AND ProduceID = @ProduceID;
    SELECT @StockBefore AS StockBeforeKg,
           @StockAfterOrder AS StockAfterOrderKg,
           @ReceiptCode AS TemporaryReceiptCode;
    ROLLBACK TRANSACTION;

    SELECT AvailableKg AS StockAfterRollbackKg
    FROM dbo.NodeInventory
    WHERE NodeID = @NodeID AND ProduceID = @ProduceID;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    SELECT ERROR_MESSAGE() AS DemoErrorMessage;
END CATCH;
GO

-- B. Cross below 15 Kg. The alert trigger fires, then the transaction rolls back.
DECLARE @AlertCustomerID INT;
DECLARE @AlertNodeID INT;
DECLARE @AlertProduceID INT;
DECLARE @AlertQuantityKg DECIMAL(10, 2);
DECLARE @AlertStockBefore DECIMAL(10, 2);
DECLARE @AlertStockAfter DECIMAL(10, 2);
DECLARE @AlertOrderID INT;
DECLARE @AlertReceiptCode NVARCHAR(10);

SELECT @AlertCustomerID = UserID FROM dbo.Users WHERE Email = 'ali@mandi.com';
SELECT @AlertNodeID = NodeID FROM dbo.CityNodes
WHERE CityName = 'Lahore' AND AreaName = 'Model Town Hub';
SELECT @AlertProduceID = ProduceID FROM dbo.Produce
WHERE ProduceName = 'Fresh Potatoes';
SELECT @AlertStockBefore = AvailableKg FROM dbo.NodeInventory
WHERE NodeID = @AlertNodeID AND ProduceID = @AlertProduceID;

IF @AlertStockBefore IS NULL OR @AlertStockBefore <= 15.00
BEGIN
    PRINT 'Block B skipped: stock is missing or 15 Kg or less.';
END
ELSE
BEGIN
    BEGIN TRY
        SET @AlertQuantityKg = @AlertStockBefore - 14.00;
        BEGIN TRANSACTION;
        EXEC dbo.sp_PlaceOrder
            @CustomerID = @AlertCustomerID,
            @NodeID = @AlertNodeID,
            @ProduceID = @AlertProduceID,
            @QuantityKg = @AlertQuantityKg,
            @PaymentMethod = 'Card',
            @NewOrderID = @AlertOrderID OUTPUT,
            @GeneratedCode = @AlertReceiptCode OUTPUT;
        SELECT @AlertStockAfter = AvailableKg FROM dbo.NodeInventory
        WHERE NodeID = @AlertNodeID AND ProduceID = @AlertProduceID;

        SELECT @AlertStockBefore AS StockBeforeKg,
               @AlertStockAfter AS StockAfterOrderKg,
               @AlertReceiptCode AS TemporaryReceiptCode;
        SELECT TOP (1) Message AS TemporaryLowStockAlert
        FROM dbo.InventoryAlerts
        WHERE NodeID = @AlertNodeID AND ProduceID = @AlertProduceID
        ORDER BY AlertID DESC;
        ROLLBACK TRANSACTION;

        SELECT AvailableKg AS StockAfterRollbackKg
        FROM dbo.NodeInventory
        WHERE NodeID = @AlertNodeID AND ProduceID = @AlertProduceID;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        SELECT ERROR_MESSAGE() AS DemoErrorMessage;
    END CATCH;
END;
GO

-- C. Give the hub procedure invalid hours. It should refuse the input.
DECLARE @ManagerID INT = NULL;

BEGIN TRY
    BEGIN TRANSACTION;
    EXEC dbo.sp_AddHub
        @CityName = 'Demo Invalid Hub',
        @AreaName = 'Bad Hours',
        @ManagerID = @ManagerID,
        @OpenTime = '15:00',
        @CloseTime = '07:00',
        @DaysOpen = 'Whole Week';
    SELECT 'Unexpected: invalid hub details were accepted.' AS ProcedureResult;
    ROLLBACK TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    SELECT ERROR_MESSAGE() AS ExpectedProcedureMessage;
END CATCH;
GO

-- D. Try to order more than the available stock. No order should be saved.
DECLARE @CustomerID INT;
DECLARE @NodeID INT;
DECLARE @ProduceID INT;
DECLARE @NewOrderID INT;
DECLARE @ReceiptCode NVARCHAR(10);
DECLARE @OrdersBefore INT;

SELECT @CustomerID = UserID FROM dbo.Users WHERE Email = 'ali@mandi.com';
SELECT @NodeID = NodeID FROM dbo.CityNodes
WHERE CityName = 'Lahore' AND AreaName = 'Model Town Hub';
SELECT @ProduceID = ProduceID FROM dbo.Produce WHERE ProduceName = 'Fresh Potatoes';
SELECT @OrdersBefore = COUNT(*) FROM dbo.Orders;

BEGIN TRY
    BEGIN TRANSACTION;
    EXEC dbo.sp_PlaceOrder
        @CustomerID = @CustomerID,
        @NodeID = @NodeID,
        @ProduceID = @ProduceID,
        @QuantityKg = 999999.00,
        @PaymentMethod = 'Card',
        @NewOrderID = @NewOrderID OUTPUT,
        @GeneratedCode = @ReceiptCode OUTPUT;
    SELECT 'Unexpected: the invalid order was accepted.' AS OrderResult;
    ROLLBACK TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    SELECT ERROR_MESSAGE() AS ExpectedOrderMessage;
END CATCH;

SELECT @OrdersBefore AS OrdersBefore,
       COUNT(*) AS OrdersAfter
FROM dbo.Orders;
GO

-- E. Show the KPI views used by the dashboards.
SELECT * FROM dbo.vw_KPI_Profit;
SELECT * FROM dbo.vw_KPI_NodeSales ORDER BY TotalSales DESC, CityName, AreaName;
GO
