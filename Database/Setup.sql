USE [master];
GO
IF DB_ID(N'PromoDeskCourse') IS NULL
    EXEC(N'CREATE DATABASE [PromoDeskCourse]');
GO
USE [PromoDeskCourse];
GO
SET XACT_ABORT ON;
SET NOCOUNT ON;
SET ANSI_NULLS ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET QUOTED_IDENTIFIER ON;
SET ARITHABORT ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET NUMERIC_ROUNDABORT OFF;

IF DB_NAME() <> N'PromoDeskCourse'
    THROW 51000, N'Подключитесь к базе PromoDeskCourse.', 1;

IF EXISTS (SELECT 1 FROM sys.extended_properties
           WHERE class = 0 AND name = N'PromoDeskCourseVersion' AND CONVERT(nvarchar(10),value) = N'1')
BEGIN
    PRINT N'Схема PromoDeskCourse уже установлена. Данные сохранены без изменений.';
    RETURN;
END;

IF EXISTS (SELECT 1 FROM sys.tables WHERE is_ms_shipped = 0)
    THROW 51001, N'В базе уже есть другие таблицы. Установка прервана без изменений.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    CREATE TABLE dbo.Employees
    (
        Id int IDENTITY PRIMARY KEY,
        Name nvarchar(100) NOT NULL UNIQUE,
        IsOwner bit NOT NULL
    );

    CREATE TABLE dbo.Sellers
    (
        Id int IDENTITY PRIMARY KEY,
        Name nvarchar(100) NOT NULL UNIQUE
    );

    CREATE TABLE dbo.Products
    (
        Id int IDENTITY PRIMARY KEY,
        SellerId int NOT NULL REFERENCES dbo.Sellers(Id),
        Sku nvarchar(60) NOT NULL,
        Title nvarchar(100) NOT NULL,
        CONSTRAINT UQ_Products_SellerSku UNIQUE (SellerId, Sku)
    );

    CREATE TABLE dbo.Campaigns
    (
        Id int IDENTITY PRIMARY KEY,
        ManagerId int NOT NULL REFERENCES dbo.Employees(Id),
        ProductId int NOT NULL REFERENCES dbo.Products(Id),
        Post nvarchar(180) NOT NULL UNIQUE,
        Published datetime2(3) NOT NULL,
        Price decimal(18,2) NOT NULL CHECK (Price > 0),
        Rate decimal(5,2) NOT NULL CHECK (Rate > 0 AND Rate <= 100),
        Budget decimal(18,2) NOT NULL CHECK (Budget > 0),
        Fee decimal(18,2) NOT NULL CHECK (Fee >= 0),
        Slots int NOT NULL CHECK (Slots > 0)
    );

    CREATE TABLE dbo.Buyers
    (
        Id int IDENTITY PRIMARY KEY,
        Alias nvarchar(80) NOT NULL UNIQUE
    );

    CREATE TABLE dbo.Claims
    (
        Id int IDENTITY PRIMARY KEY,
        CampaignId int NOT NULL REFERENCES dbo.Campaigns(Id),
        BuyerId int NOT NULL REFERENCES dbo.Buyers(Id),
        OrderNo nvarchar(60) NOT NULL UNIQUE,
        PaidPrice decimal(18,2) NOT NULL CHECK (PaidPrice > 0),
        Amount decimal(18,2) NOT NULL,
        State int NOT NULL CHECK (State BETWEEN 0 AND 6),
        Created datetime2(3) NOT NULL,
        PurchaseProof nvarchar(200) NULL,
        ReviewProof nvarchar(200) NULL,
        Stars int NULL,
        Receipt nvarchar(200) NULL,
        Reason nvarchar(200) NULL,
        CONSTRAINT UQ_Claims_CampaignBuyer UNIQUE (CampaignId, BuyerId),
        CONSTRAINT CK_Claims_Amount CHECK (Amount > 0 AND Amount <= PaidPrice),
        CONSTRAINT CK_Claims_Purchase CHECK
        (
            (State IN (0,4) AND PurchaseProof IS NULL)
            OR (State IN (1,2,3,5,6) AND PurchaseProof IS NOT NULL AND LEN(PurchaseProof) > 0)
        ),
        CONSTRAINT CK_Claims_Review CHECK
        (
            (State IN (0,1,4,5) AND ReviewProof IS NULL AND Stars IS NULL)
            OR (ReviewProof IS NOT NULL AND LEN(ReviewProof) > 0 AND Stars IS NOT NULL AND
                ((State IN (2,3) AND Stars = 5) OR (State = 6 AND Stars BETWEEN 1 AND 4)
                 OR (State = 5 AND Stars BETWEEN 1 AND 5)))
        ),
        CONSTRAINT CK_Claims_Payment CHECK
        (
            (State = 3 AND Receipt IS NOT NULL AND LEN(Receipt) > 0)
            OR (State <> 3 AND Receipt IS NULL)
        ),
        CONSTRAINT CK_Claims_Reason CHECK
        (
            State NOT IN (4,5) OR (Reason IS NOT NULL AND LEN(Reason) > 0)
        )
    );

    CREATE UNIQUE INDEX UX_Claims_PurchaseProof ON dbo.Claims(PurchaseProof) WHERE PurchaseProof IS NOT NULL;
    CREATE UNIQUE INDEX UX_Claims_ReviewProof ON dbo.Claims(ReviewProof) WHERE ReviewProof IS NOT NULL;
    CREATE UNIQUE INDEX UX_Claims_Receipt ON dbo.Claims(Receipt) WHERE Receipt IS NOT NULL;

    CREATE TABLE dbo.Movements
    (
        Id int IDENTITY PRIMARY KEY,
        ClaimId int NOT NULL REFERENCES dbo.Claims(Id),
        EmployeeId int NOT NULL REFERENCES dbo.Employees(Id),
        State int NOT NULL CHECK (State BETWEEN 0 AND 6),
        Occurred datetime2(3) NOT NULL,
        Detail nvarchar(300) NOT NULL,
        CONSTRAINT UQ_Movements_ClaimState UNIQUE (ClaimId, State)
    );

    CREATE INDEX IX_Movements_Occurred ON dbo.Movements(Occurred, Id) INCLUDE (ClaimId, EmployeeId, State);

    DECLARE @now datetime2(3) = DATEADD(hour, 3, SYSUTCDATETIME());
    DECLARE @today datetime2(3) = CONVERT(date, @now);
    DECLARE @tick int = DATEDIFF(millisecond, @today, @now) / 16;

    INSERT dbo.Employees(Name, IsOwner) VALUES
        (N'Ирина Белова', 1), (N'Анна Орлова', 0), (N'Максим Левин', 0);

    INSERT dbo.Sellers(Name) VALUES (N'Тёплый дом'), (N'Свет и форма');

    INSERT dbo.Products (SellerId, Sku, Title)
    SELECT Id, N'TM-450', N'Термокружка 450 мл' FROM dbo.Sellers WHERE Name = N'Тёплый дом'
    UNION ALL
    SELECT Id, N'LED-01', N'Лампа настольная' FROM dbo.Sellers WHERE Name = N'Свет и форма';

    DECLARE @anna int = (SELECT Id FROM dbo.Employees WHERE Name = N'Анна Орлова');
    DECLARE @maxim int = (SELECT Id FROM dbo.Employees WHERE Name = N'Максим Левин');

    INSERT dbo.Campaigns (ManagerId, ProductId, Post, Published, Price, Rate, Budget, Fee, Slots)
    SELECT @anna, Id, N'Демо-канал / 101', DATEADD(millisecond, @tick, @today), 2000, 50, 5000, 1200, 5
    FROM dbo.Products WHERE Sku = N'TM-450';
    DECLARE @cup int = CONVERT(int, SCOPE_IDENTITY());

    INSERT dbo.Campaigns (ManagerId, ProductId, Post, Published, Price, Rate, Budget, Fee, Slots)
    SELECT @maxim, Id, N'Демо-канал / 102', DATEADD(millisecond, 2 * @tick, @today), 1390, 40, 1700, 800, 6
    FROM dbo.Products WHERE Sku = N'LED-01';
    DECLARE @lamp int = CONVERT(int, SCOPE_IDENTITY());

    DECLARE @samples TABLE
    (
        CampaignId int, Buyer nvarchar(80), OrderNo nvarchar(60), PaidPrice decimal(18,2),
        State int, PurchaseProof nvarchar(200), ReviewProof nvarchar(200), Stars int,
        Receipt nvarchar(200), Reason nvarchar(200)
    );
    INSERT @samples VALUES
        (@cup, N'@demo_iris', N'TM-1001', 2000, 3, N'CHK-001', N'REV-001', 5, N'PAY-001', NULL),
        (@cup, N'@demo_olga', N'TM-1002', 1800, 2, N'CHK-002', N'REV-002', 5, NULL, NULL),
        (@cup, N'@demo_pavel', N'TM-1003', 1600, 1, N'CHK-003', NULL, NULL, NULL, NULL),
        (@cup, N'@demo_lev', N'TM-1004', 2000, 0, NULL, NULL, NULL, NULL, NULL),
        (@cup, N'@demo_marina', N'TM-1005', 1800, 4, NULL, NULL, NULL, NULL, N'Заказ не получен'),
        (@cup, N'@demo_gleb', N'TM-1006', 1600, 6, N'CHK-006', N'REV-006', 3, NULL, NULL),
        (@lamp, N'@demo_olga', N'LP-2001', 1350, 3, N'CHK-007', N'REV-007', 5, N'PAY-007', NULL),
        (@lamp, N'@demo_tanya', N'LP-2002', 1300, 5, N'CHK-008', NULL, NULL, NULL, N'Возврат товара до выплаты'),
        (@lamp, N'@demo_egor', N'LP-2003', 1390, 0, NULL, NULL, NULL, NULL, NULL);

    INSERT dbo.Buyers(Alias) SELECT DISTINCT Buyer FROM @samples;
    INSERT dbo.Claims (CampaignId, BuyerId, OrderNo, PaidPrice, Amount, State, Created,
                       PurchaseProof, ReviewProof, Stars, Receipt, Reason)
    SELECT s.CampaignId, b.Id, s.OrderNo, s.PaidPrice, ROUND(s.PaidPrice * c.Rate / 100, 2), s.State,
           DATEADD(millisecond,
               (CASE s.OrderNo WHEN N'TM-1005' THEN 3 WHEN N'TM-1006' THEN 5 ELSE 9 END) * @tick, @today),
           s.PurchaseProof, s.ReviewProof, s.Stars, s.Receipt, s.Reason
    FROM @samples s
    JOIN dbo.Campaigns c ON c.Id = s.CampaignId
    JOIN dbo.Buyers b ON b.Alias = s.Buyer
    ORDER BY CASE s.OrderNo WHEN N'TM-1005' THEN 0 WHEN N'TM-1006' THEN 1 ELSE 2 END, s.OrderNo;

    INSERT dbo.Movements (ClaimId, EmployeeId, State, Occurred, Detail)
    SELECT a.Id, c.ManagerId, v.StepCode, DATEADD(millisecond, v.Moment * @tick, a.Created), v.Detail
    FROM dbo.Claims a
    JOIN dbo.Campaigns c ON c.Id = a.CampaignId
    CROSS APPLY (VALUES
        (0, 0, CONCAT(N'Заказ ', a.OrderNo)),
        (1, 1, CONCAT(N'Выкуп подтверждён. ', a.PurchaseProof)),
        (2, 3, CONCAT(N'Оценка 5. ', a.ReviewProof)),
        (3, 6, CONCAT(N'Выплата. ', a.Receipt)),
        (4, 1, a.Reason),
        (5, 2, a.Reason),
        (6, 3, CONCAT(N'Оценка ', a.Stars, N'. ', a.ReviewProof))
    ) v(StepCode, Moment, Detail)
    WHERE v.StepCode = 0 OR (v.StepCode = 1 AND a.PurchaseProof IS NOT NULL)
          OR (v.StepCode = 2 AND a.Stars = 5) OR v.StepCode = a.State
    ORDER BY DATEADD(millisecond, v.Moment * @tick, a.Created), a.Id, v.Moment;

    EXEC sys.sp_addextendedproperty @name=N'PromoDeskCourseVersion', @value=N'1';
    COMMIT;
    PRINT N'Установка завершена. Созданы 2 кампании и 9 учебных заявок.';
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK;
    THROW;
END CATCH;
GO
