USE RestaurantManagementSystem;
GO

CREATE OR ALTER VIEW dbo.vw_PaidSales
AS
SELECT
    r.ReceiptId,
    r.OrderId,
    r.TotalAmount,
    r.Subtotal,
    r.Tax,
    r.DeliveryCharge,
    o.OrderDate,
    o.Status AS OrderStatus,
    o.OrderNo,
    o.CustomerId
FROM dbo.Receipt r
INNER JOIN dbo.CustomerOrder o ON o.OrderId = r.OrderId
INNER JOIN dbo.Payment p ON p.PaymentId = r.PaymentId
WHERE p.Status = N'Paid';
GO

CREATE OR ALTER VIEW dbo.vw_OrderItemSales
AS
SELECT
    o.OrderId,
    o.OrderDate,
    o.Status,
    mi.ItemName,
    mc.CategoryName,
    od.Quantity,
    od.UnitPrice,
    (od.Quantity * od.UnitPrice) AS LineTotal
FROM dbo.OrderDetail od
INNER JOIN dbo.CustomerOrder o ON o.OrderId = od.OrderId
INNER JOIN dbo.MenuItem mi ON mi.ItemId = od.ItemId
INNER JOIN dbo.MenuCategory mc ON mc.CategoryId = mi.CategoryId
WHERE o.Status <> N'Cancelled';
GO

CREATE OR ALTER TRIGGER dbo.trg_OrderDetail_UpdateTotal
ON dbo.OrderDetail
AFTER INSERT, UPDATE, DELETE
AS
BEGIN
    SET NOCOUNT ON;

    ;WITH Affected AS (
        SELECT OrderId FROM inserted
        UNION
        SELECT OrderId FROM deleted
    )
    UPDATE o
    SET TotalAmount = ISNULL((
        SELECT SUM(d.Quantity * d.UnitPrice)
        FROM dbo.OrderDetail d
        WHERE d.OrderId = o.OrderId
    ), 0)
    FROM dbo.CustomerOrder o
    INNER JOIN Affected a ON a.OrderId = o.OrderId;
END
GO

CREATE OR ALTER TRIGGER dbo.trg_MenuItem_PriceAudit
ON dbo.MenuItem
AFTER UPDATE
AS
BEGIN
    SET NOCOUNT ON;

    INSERT INTO dbo.MenuPriceAudit (ItemId, OldPrice, NewPrice)
    SELECT i.ItemId, d.Price, i.Price
    FROM inserted i
    INNER JOIN deleted d ON d.ItemId = i.ItemId
    WHERE i.Price <> d.Price;
END
GO

CREATE OR ALTER TRIGGER dbo.trg_Payment_ConfirmOrder
ON dbo.Payment
AFTER UPDATE
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE o
    SET Status = N'Confirmed'
    FROM dbo.CustomerOrder o
    INNER JOIN inserted i ON i.OrderId = o.OrderId
    INNER JOIN deleted d ON d.PaymentId = i.PaymentId
    WHERE i.Status = N'Paid'
      AND ISNULL(d.Status, N'') <> N'Paid'
      AND o.Status = N'Pending';
END
GO

CREATE OR ALTER PROCEDURE dbo.sp_CreateOrder
    @CustomerId INT,
    @OrderType NVARCHAR(20),
    @Address NVARCHAR(250),
    @DeliveryType NVARCHAR(20),
    @DeliveryCharge DECIMAL(10,2),
    @ItemsJson NVARCHAR(MAX),
    @OrderId INT OUTPUT,
    @OrderNo NVARCHAR(30) OUTPUT,
    @Subtotal DECIMAL(10,2) OUTPUT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    BEGIN TRAN;

    DECLARE @Prefix NVARCHAR(20) = N'ORD-' + CONVERT(NVARCHAR(8), SYSDATETIME(), 112) + N'-';
    SELECT @OrderNo = @Prefix + RIGHT(N'0000' + CAST(ISNULL(MAX(OrderId), 0) + 1 AS NVARCHAR(10)), 4)
    FROM dbo.CustomerOrder WITH (UPDLOCK, HOLDLOCK);

    INSERT INTO dbo.CustomerOrder (CustomerId, OrderNo, OrderType, Status, TotalAmount)
    VALUES (@CustomerId, @OrderNo, @OrderType, N'Pending', 0);

    SET @OrderId = CAST(SCOPE_IDENTITY() AS INT);

    INSERT INTO dbo.OrderDetail (OrderId, ItemId, Quantity, UnitPrice)
    SELECT @OrderId, j.ItemId, j.Quantity, m.Price
    FROM OPENJSON(@ItemsJson)
        WITH (ItemId INT '$.itemId', Quantity INT '$.quantity') j
    INNER JOIN dbo.MenuItem m ON m.ItemId = j.ItemId
    WHERE m.IsAvailable = 1 AND j.Quantity > 0;

    IF @@ROWCOUNT = 0
    BEGIN
        ROLLBACK;
        THROW 50001, 'No valid menu items in the order.', 1;
    END

    SELECT @Subtotal = SUM(Quantity * UnitPrice)
    FROM dbo.OrderDetail
    WHERE OrderId = @OrderId;

    UPDATE dbo.CustomerOrder
    SET TotalAmount = @Subtotal
    WHERE OrderId = @OrderId;

    IF @OrderType = N'Delivery'
    BEGIN
        INSERT INTO dbo.Delivery (OrderId, Address, DeliveryType, DeliveryCharge, Status)
        VALUES (@OrderId, @Address, @DeliveryType, @DeliveryCharge, N'Pending');
    END

    COMMIT;
END
GO

CREATE OR ALTER PROCEDURE dbo.sp_VerifyOtp
    @UserId INT,
    @OtpCode NVARCHAR(6),
    @IsValid BIT OUTPUT
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @TokenId INT;
    SELECT TOP 1 @TokenId = TokenId
    FROM dbo.VerificationToken
    WHERE UserId = @UserId
      AND OtpCode = @OtpCode
      AND IsUsed = 0
      AND ExpiresAt > SYSDATETIME()
    ORDER BY TokenId DESC;

    IF @TokenId IS NULL
    BEGIN
        SET @IsValid = 0;
        RETURN;
    END

    UPDATE dbo.VerificationToken SET IsUsed = 1 WHERE TokenId = @TokenId;
    UPDATE dbo.[User] SET IsVerified = 1 WHERE UserId = @UserId;
    SET @IsValid = 1;
END
GO

CREATE OR ALTER PROCEDURE dbo.sp_UpdateDeliveryStatus
    @DeliveryId INT,
    @Status NVARCHAR(20)
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE dbo.Delivery
    SET Status = @Status
    WHERE DeliveryId = @DeliveryId;

    UPDATE o
    SET Status = @Status
    FROM dbo.CustomerOrder o
    INNER JOIN dbo.Delivery d ON d.OrderId = o.OrderId
    WHERE d.DeliveryId = @DeliveryId;
END
GO

CREATE OR ALTER PROCEDURE dbo.sp_GetReceipt
    @ReceiptId INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        r.ReceiptId,
        r.ReceiptNo,
        r.OrderId,
        o.OrderNo,
        o.OrderDate,
        o.OrderType,
        u.FullName AS CustomerName,
        r.Subtotal,
        r.Tax,
        r.DeliveryCharge,
        r.TotalAmount,
        p.Method AS PaymentMethod,
        p.Status AS PaymentStatus
    FROM dbo.Receipt r
    INNER JOIN dbo.CustomerOrder o ON o.OrderId = r.OrderId
    INNER JOIN dbo.Customer c ON c.CustomerId = o.CustomerId
    INNER JOIN dbo.[User] u ON u.UserId = c.UserId
    INNER JOIN dbo.Payment p ON p.PaymentId = r.PaymentId
    WHERE r.ReceiptId = @ReceiptId;
END
GO

CREATE OR ALTER PROCEDURE dbo.sp_GetSalesSummary
    @From DATETIME2,
    @To DATETIME2
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @Start DATETIME2 = CAST(CAST(SYSDATETIME() AS DATE) AS DATETIME2);
    DECLARE @End DATETIME2 = DATEADD(DAY, 1, @Start);
    DECLARE @Until DATETIME2 = DATEADD(DAY, 1, CAST(@To AS DATE));

    SELECT
        ISNULL((SELECT SUM(TotalAmount) FROM dbo.vw_PaidSales WHERE OrderDate >= @Start AND OrderDate < @End), 0) AS TodaySales,
        ISNULL((SELECT SUM(TotalAmount) FROM dbo.vw_PaidSales WHERE OrderDate >= @From AND OrderDate < @Until), 0) AS TotalRevenue,
        (SELECT COUNT(*) FROM dbo.CustomerOrder WHERE OrderDate >= @From AND OrderDate < @Until) AS TotalOrders,
        (SELECT COUNT(*) FROM dbo.CustomerOrder WHERE Status = N'Pending' AND OrderDate >= @From AND OrderDate < @Until) AS PendingOrders;
END
GO

CREATE OR ALTER PROCEDURE dbo.sp_GetRevenueByDay
    @From DATETIME2,
    @To DATETIME2
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @Until DATETIME2 = DATEADD(DAY, 1, CAST(@To AS DATE));

    SELECT CAST(OrderDate AS DATE) AS SaleDate, SUM(TotalAmount) AS Revenue
    FROM dbo.vw_PaidSales
    WHERE OrderDate >= @From AND OrderDate < @Until
    GROUP BY CAST(OrderDate AS DATE)
    ORDER BY SaleDate;
END
GO

CREATE OR ALTER PROCEDURE dbo.sp_GetTopItems
    @From DATETIME2,
    @To DATETIME2
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @Until DATETIME2 = DATEADD(DAY, 1, CAST(@To AS DATE));

    SELECT TOP (5)
        ItemName,
        SUM(Quantity) AS QtySold,
        SUM(LineTotal) AS Revenue
    FROM dbo.vw_OrderItemSales
    WHERE OrderDate >= @From AND OrderDate < @Until
    GROUP BY ItemName
    ORDER BY QtySold DESC, Revenue DESC;
END
GO

CREATE OR ALTER PROCEDURE dbo.sp_GetSalesByCategory
    @From DATETIME2,
    @To DATETIME2
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @Until DATETIME2 = DATEADD(DAY, 1, CAST(@To AS DATE));

    SELECT CategoryName, SUM(LineTotal) AS Revenue
    FROM dbo.vw_OrderItemSales
    WHERE OrderDate >= @From AND OrderDate < @Until
    GROUP BY CategoryName
    ORDER BY Revenue DESC;
END
GO

CREATE OR ALTER PROCEDURE dbo.sp_GetOrderStatusCounts
    @From DATETIME2,
    @To DATETIME2
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @Until DATETIME2 = DATEADD(DAY, 1, CAST(@To AS DATE));

    SELECT Status, COUNT(*) AS OrderCount
    FROM dbo.CustomerOrder
    WHERE OrderDate >= @From AND OrderDate < @Until
    GROUP BY Status;
END
GO
