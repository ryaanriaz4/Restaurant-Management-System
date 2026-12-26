USE master;
GO
IF DB_ID(N'RestaurantManagementSystem') IS NULL
    CREATE DATABASE RestaurantManagementSystem;
GO
USE RestaurantManagementSystem;
GO

IF OBJECT_ID(N'dbo.Receipt', N'U')           IS NOT NULL DROP TABLE dbo.Receipt;
IF OBJECT_ID(N'dbo.Payment', N'U')           IS NOT NULL DROP TABLE dbo.Payment;
IF OBJECT_ID(N'dbo.Delivery', N'U')          IS NOT NULL DROP TABLE dbo.Delivery;
IF OBJECT_ID(N'dbo.OrderDetail', N'U')       IS NOT NULL DROP TABLE dbo.OrderDetail;
IF OBJECT_ID(N'dbo.CustomerOrder', N'U')     IS NOT NULL DROP TABLE dbo.CustomerOrder;
IF OBJECT_ID(N'dbo.MenuPriceAudit', N'U')    IS NOT NULL DROP TABLE dbo.MenuPriceAudit;
IF OBJECT_ID(N'dbo.MenuItem', N'U')          IS NOT NULL DROP TABLE dbo.MenuItem;
IF OBJECT_ID(N'dbo.MenuCategory', N'U')      IS NOT NULL DROP TABLE dbo.MenuCategory;
IF OBJECT_ID(N'dbo.ContactMessage', N'U')    IS NOT NULL DROP TABLE dbo.ContactMessage;
IF OBJECT_ID(N'dbo.Customer', N'U')          IS NOT NULL DROP TABLE dbo.Customer;
IF OBJECT_ID(N'dbo.VerificationToken', N'U') IS NOT NULL DROP TABLE dbo.VerificationToken;
IF OBJECT_ID(N'dbo.PanelAccess', N'U')       IS NOT NULL DROP TABLE dbo.PanelAccess;
IF OBJECT_ID(N'dbo.Panel', N'U')             IS NOT NULL DROP TABLE dbo.Panel;
IF OBJECT_ID(N'dbo.[User]', N'U')            IS NOT NULL DROP TABLE dbo.[User];
IF OBJECT_ID(N'dbo.[Role]', N'U')            IS NOT NULL DROP TABLE dbo.[Role];
GO

CREATE TABLE dbo.[Role] (
    RoleId    INT IDENTITY(1,1) NOT NULL,
    RoleName  NVARCHAR(50) NOT NULL,
    CONSTRAINT PK_Role PRIMARY KEY (RoleId),
    CONSTRAINT UQ_Role_RoleName UNIQUE (RoleName)
);

CREATE TABLE dbo.[User] (
    UserId        INT IDENTITY(1,1) NOT NULL,
    RoleId        INT NOT NULL,
    FullName      NVARCHAR(100) NOT NULL,
    Email         NVARCHAR(150) NOT NULL,
    PasswordHash  NVARCHAR(255) NOT NULL,
    IsVerified    BIT NOT NULL CONSTRAINT DF_User_IsVerified DEFAULT 0,
    CreatedAt     DATETIME2 NOT NULL CONSTRAINT DF_User_CreatedAt DEFAULT SYSDATETIME(),
    CONSTRAINT PK_User PRIMARY KEY (UserId),
    CONSTRAINT UQ_User_Email UNIQUE (Email),
    CONSTRAINT CK_User_Email CHECK (Email LIKE '%_@_%._%'),
    CONSTRAINT FK_User_Role FOREIGN KEY (RoleId) REFERENCES dbo.[Role](RoleId)
);

CREATE TABLE dbo.Panel (
    PanelId    INT IDENTITY(1,1) NOT NULL,
    PanelName  NVARCHAR(100) NOT NULL,
    IsActive   BIT NOT NULL CONSTRAINT DF_Panel_IsActive DEFAULT 1,
    CONSTRAINT PK_Panel PRIMARY KEY (PanelId),
    CONSTRAINT UQ_Panel_PanelName UNIQUE (PanelName)
);

CREATE TABLE dbo.PanelAccess (
    AccessId  INT IDENTITY(1,1) NOT NULL,
    RoleId    INT NULL,
    PanelId   INT NOT NULL,
    UserId    INT NULL,
    CONSTRAINT PK_PanelAccess PRIMARY KEY (AccessId),
    CONSTRAINT CK_PanelAccess_Target CHECK (RoleId IS NOT NULL OR UserId IS NOT NULL),
    CONSTRAINT FK_PanelAccess_Role  FOREIGN KEY (RoleId)  REFERENCES dbo.[Role](RoleId),
    CONSTRAINT FK_PanelAccess_Panel FOREIGN KEY (PanelId) REFERENCES dbo.Panel(PanelId),
    CONSTRAINT FK_PanelAccess_User  FOREIGN KEY (UserId)  REFERENCES dbo.[User](UserId)
);

CREATE TABLE dbo.VerificationToken (
    TokenId    INT IDENTITY(1,1) NOT NULL,
    UserId     INT NOT NULL,
    LinkToken  NVARCHAR(100) NOT NULL,
    OtpCode    NVARCHAR(6) NOT NULL,
    ExpiresAt  DATETIME2 NOT NULL,
    IsUsed     BIT NOT NULL CONSTRAINT DF_VerificationToken_IsUsed DEFAULT 0,
    CONSTRAINT PK_VerificationToken PRIMARY KEY (TokenId),
    CONSTRAINT UQ_VerificationToken_Link UNIQUE (LinkToken),
    CONSTRAINT CK_VerificationToken_Otp CHECK (LEN(OtpCode) = 6),
    CONSTRAINT FK_VerificationToken_User FOREIGN KEY (UserId) REFERENCES dbo.[User](UserId)
);

CREATE TABLE dbo.Customer (
    CustomerId      INT IDENTITY(1,1) NOT NULL,
    UserId          INT NOT NULL,
    Phone           NVARCHAR(20) NULL,
    DefaultAddress  NVARCHAR(250) NULL,
    OnboardingDone  BIT NOT NULL CONSTRAINT DF_Customer_OnboardingDone DEFAULT 0,
    CONSTRAINT PK_Customer PRIMARY KEY (CustomerId),
    CONSTRAINT UQ_Customer_UserId UNIQUE (UserId),
    CONSTRAINT FK_Customer_User FOREIGN KEY (UserId) REFERENCES dbo.[User](UserId)
);

CREATE TABLE dbo.ContactMessage (
    MessageId    INT IDENTITY(1,1) NOT NULL,
    CustomerId   INT NOT NULL,
    Subject      NVARCHAR(150) NOT NULL,
    MessageText  NVARCHAR(1000) NOT NULL,
    SentAt       DATETIME2 NOT NULL CONSTRAINT DF_ContactMessage_SentAt DEFAULT SYSDATETIME(),
    CONSTRAINT PK_ContactMessage PRIMARY KEY (MessageId),
    CONSTRAINT FK_ContactMessage_Customer FOREIGN KEY (CustomerId) REFERENCES dbo.Customer(CustomerId)
);

CREATE TABLE dbo.MenuCategory (
    CategoryId    INT IDENTITY(1,1) NOT NULL,
    CategoryName  NVARCHAR(100) NOT NULL,
    CONSTRAINT PK_MenuCategory PRIMARY KEY (CategoryId),
    CONSTRAINT UQ_MenuCategory_Name UNIQUE (CategoryName)
);

CREATE TABLE dbo.MenuItem (
    ItemId       INT IDENTITY(1,1) NOT NULL,
    CategoryId   INT NOT NULL,
    ItemName     NVARCHAR(100) NOT NULL,
    Price        DECIMAL(10,2) NOT NULL,
    ImageUrl     NVARCHAR(250) NULL,
    IsAvailable  BIT NOT NULL CONSTRAINT DF_MenuItem_IsAvailable DEFAULT 1,
    CONSTRAINT PK_MenuItem PRIMARY KEY (ItemId),
    CONSTRAINT CK_MenuItem_Price CHECK (Price >= 0),
    CONSTRAINT FK_MenuItem_MenuCategory FOREIGN KEY (CategoryId) REFERENCES dbo.MenuCategory(CategoryId)
);

CREATE TABLE dbo.MenuPriceAudit (
    AuditId    INT IDENTITY(1,1) NOT NULL,
    ItemId     INT NOT NULL,
    OldPrice   DECIMAL(10,2) NOT NULL,
    NewPrice   DECIMAL(10,2) NOT NULL,
    ChangedAt  DATETIME2 NOT NULL CONSTRAINT DF_MenuPriceAudit_ChangedAt DEFAULT SYSDATETIME(),
    CONSTRAINT PK_MenuPriceAudit PRIMARY KEY (AuditId),
    CONSTRAINT FK_MenuPriceAudit_MenuItem FOREIGN KEY (ItemId) REFERENCES dbo.MenuItem(ItemId)
);

CREATE TABLE dbo.CustomerOrder (
    OrderId      INT IDENTITY(1,1) NOT NULL,
    CustomerId   INT NOT NULL,
    OrderNo      NVARCHAR(30) NOT NULL,
    OrderDate    DATETIME2 NOT NULL CONSTRAINT DF_CustomerOrder_OrderDate DEFAULT SYSDATETIME(),
    OrderType    NVARCHAR(20) NOT NULL CONSTRAINT DF_CustomerOrder_OrderType DEFAULT 'Delivery',
    Status       NVARCHAR(20) NOT NULL CONSTRAINT DF_CustomerOrder_Status DEFAULT 'Pending',
    TotalAmount  DECIMAL(10,2) NOT NULL CONSTRAINT DF_CustomerOrder_Total DEFAULT 0,
    CONSTRAINT PK_CustomerOrder PRIMARY KEY (OrderId),
    CONSTRAINT UQ_CustomerOrder_OrderNo UNIQUE (OrderNo),
    CONSTRAINT CK_CustomerOrder_OrderType CHECK (OrderType IN ('Delivery','Takeaway','Dine-in')),
    CONSTRAINT CK_CustomerOrder_Status CHECK (Status IN ('Pending','Confirmed','Preparing','Dispatched','Delivered','Cancelled')),
    CONSTRAINT CK_CustomerOrder_Total CHECK (TotalAmount >= 0),
    CONSTRAINT FK_CustomerOrder_Customer FOREIGN KEY (CustomerId) REFERENCES dbo.Customer(CustomerId)
);

CREATE TABLE dbo.OrderDetail (
    DetailId   INT IDENTITY(1,1) NOT NULL,
    OrderId    INT NOT NULL,
    ItemId     INT NOT NULL,
    Quantity   INT NOT NULL,
    UnitPrice  DECIMAL(10,2) NOT NULL,
    CONSTRAINT PK_OrderDetail PRIMARY KEY (DetailId),
    CONSTRAINT CK_OrderDetail_Quantity CHECK (Quantity > 0),
    CONSTRAINT CK_OrderDetail_UnitPrice CHECK (UnitPrice >= 0),
    CONSTRAINT FK_OrderDetail_CustomerOrder FOREIGN KEY (OrderId) REFERENCES dbo.CustomerOrder(OrderId),
    CONSTRAINT FK_OrderDetail_MenuItem FOREIGN KEY (ItemId) REFERENCES dbo.MenuItem(ItemId)
);

CREATE TABLE dbo.Delivery (
    DeliveryId      INT IDENTITY(1,1) NOT NULL,
    OrderId         INT NOT NULL,
    Address         NVARCHAR(250) NOT NULL,
    DeliveryType    NVARCHAR(20) NOT NULL CONSTRAINT DF_Delivery_Type DEFAULT 'Standard',
    DeliveryCharge  DECIMAL(10,2) NOT NULL CONSTRAINT DF_Delivery_Charge DEFAULT 0,
    Status          NVARCHAR(20) NOT NULL CONSTRAINT DF_Delivery_Status DEFAULT 'Pending',
    CONSTRAINT PK_Delivery PRIMARY KEY (DeliveryId),
    CONSTRAINT UQ_Delivery_OrderId UNIQUE (OrderId),
    CONSTRAINT CK_Delivery_Type CHECK (DeliveryType IN ('Standard','Express')),
    CONSTRAINT CK_Delivery_Status CHECK (Status IN ('Pending','Preparing','Dispatched','Delivered','Cancelled')),
    CONSTRAINT CK_Delivery_Charge CHECK (DeliveryCharge >= 0),
    CONSTRAINT FK_Delivery_CustomerOrder FOREIGN KEY (OrderId) REFERENCES dbo.CustomerOrder(OrderId)
);

CREATE TABLE dbo.Payment (
    PaymentId    INT IDENTITY(1,1) NOT NULL,
    OrderId      INT NOT NULL,
    Method       NVARCHAR(30) NOT NULL,
    Amount       DECIMAL(10,2) NOT NULL,
    Status       NVARCHAR(20) NOT NULL CONSTRAINT DF_Payment_Status DEFAULT 'Pending',
    PaymentDate  DATETIME2 NOT NULL CONSTRAINT DF_Payment_Date DEFAULT SYSDATETIME(),
    CONSTRAINT PK_Payment PRIMARY KEY (PaymentId),
    CONSTRAINT CK_Payment_Method CHECK (Method IN ('Cash','Card','Online Wallet')),
    CONSTRAINT CK_Payment_Status CHECK (Status IN ('Pending','Paid','Failed','Refunded')),
    CONSTRAINT CK_Payment_Amount CHECK (Amount >= 0),
    CONSTRAINT FK_Payment_CustomerOrder FOREIGN KEY (OrderId) REFERENCES dbo.CustomerOrder(OrderId)
);

CREATE TABLE dbo.Receipt (
    ReceiptId       INT IDENTITY(1,1) NOT NULL,
    OrderId         INT NOT NULL,
    PaymentId       INT NOT NULL,
    ReceiptNo       NVARCHAR(30) NOT NULL,
    Subtotal        DECIMAL(10,2) NOT NULL,
    Tax             DECIMAL(10,2) NOT NULL CONSTRAINT DF_Receipt_Tax DEFAULT 0,
    DeliveryCharge  DECIMAL(10,2) NOT NULL CONSTRAINT DF_Receipt_Charge DEFAULT 0,
    TotalAmount     DECIMAL(10,2) NOT NULL,
    CONSTRAINT PK_Receipt PRIMARY KEY (ReceiptId),
    CONSTRAINT UQ_Receipt_OrderId UNIQUE (OrderId),
    CONSTRAINT UQ_Receipt_ReceiptNo UNIQUE (ReceiptNo),
    CONSTRAINT CK_Receipt_Amounts CHECK (Subtotal >= 0 AND Tax >= 0 AND DeliveryCharge >= 0 AND TotalAmount >= 0),
    CONSTRAINT FK_Receipt_CustomerOrder FOREIGN KEY (OrderId) REFERENCES dbo.CustomerOrder(OrderId),
    CONSTRAINT FK_Receipt_Payment FOREIGN KEY (PaymentId) REFERENCES dbo.Payment(PaymentId)
);
GO

INSERT INTO dbo.[Role] (RoleName) VALUES (N'Admin'), (N'Customer'), (N'Staff');
INSERT INTO dbo.Panel (PanelName) VALUES (N'Admin Panel'), (N'Customer Panel');
INSERT INTO dbo.MenuCategory (CategoryName) VALUES (N'Starters'), (N'Main Course'), (N'Drinks');
INSERT INTO dbo.MenuItem (CategoryId, ItemName, Price) VALUES
    (1, N'Samosa', 150), (2, N'Chicken Karahi', 1800), (3, N'Mint Margarita', 250);
GO

SELECT COUNT(*) AS TablesCreated FROM sys.tables WHERE name <> N'sysdiagrams';
GO