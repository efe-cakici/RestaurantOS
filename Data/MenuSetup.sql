
-- ============================================================
-- RESTAURANTOS | MENU DATABASE SETUP
-- Database: RestaurantOS
-- Schema: dbo
-- Version: 1.0
--
-- Categories: 4
-- Menu Items: 72
-- Currency: USD
-- Duration unit: seconds
--
-- Safe to run again:
-- Existing tables and products are not recreated or deleted.
-- Existing product values and activation choices are preserved.
-- ============================================================

USE [RestaurantOS];
GO


-- ============================================================
-- 01. CATEGORIES TABLE
-- ============================================================

IF OBJECT_ID(N'dbo.Categories', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Categories
    (
        CategoryId INT IDENTITY(1,1) NOT NULL
            CONSTRAINT PK_Categories PRIMARY KEY,

        CategoryCode VARCHAR(20) NOT NULL,

        CategoryName NVARCHAR(50) NOT NULL,

        DisplayOrder TINYINT NOT NULL,

        CONSTRAINT UQ_Categories_Code
            UNIQUE (CategoryCode),

        CONSTRAINT UQ_Categories_DisplayOrder
            UNIQUE (DisplayOrder),

        CONSTRAINT CK_Categories_DisplayOrder
            CHECK (DisplayOrder > 0)
    );
END;
GO


-- ============================================================
-- 02. MENU ITEMS TABLE
-- ============================================================

IF OBJECT_ID(N'dbo.MenuItems', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.MenuItems
    (
        MenuItemId INT IDENTITY(1,1) NOT NULL
            CONSTRAINT PK_MenuItems PRIMARY KEY,

        CategoryId INT NOT NULL,

        ItemCode VARCHAR(20) NOT NULL,

        NameEn NVARCHAR(120) NOT NULL,

        NameTr NVARCHAR(120) NOT NULL,

        PriceUsd DECIMAL(10,2) NOT NULL,

        PreparationSeconds INT NOT NULL,

        ConsumptionSeconds INT NOT NULL,

        -- NULL = Undecided
        -- 0    = Inactive
        -- 1    = Active
        IsActive BIT NULL,

        DisplayOrder SMALLINT NOT NULL,

        -- Optional future product image
        ImagePath NVARCHAR(260) NULL,

        CreatedAtUtc DATETIME2(0) NOT NULL
            CONSTRAINT DF_MenuItems_CreatedAtUtc
            DEFAULT SYSUTCDATETIME(),

        CONSTRAINT FK_MenuItems_Categories
            FOREIGN KEY (CategoryId)
            REFERENCES dbo.Categories(CategoryId),

        CONSTRAINT UQ_MenuItems_ItemCode
            UNIQUE (ItemCode),

        CONSTRAINT UQ_MenuItems_Category_DisplayOrder
            UNIQUE (CategoryId, DisplayOrder),

        CONSTRAINT CK_MenuItems_Price
            CHECK (PriceUsd > 0),

        CONSTRAINT CK_MenuItems_Preparation
            CHECK (PreparationSeconds > 0),

        CONSTRAINT CK_MenuItems_Consumption
            CHECK (ConsumptionSeconds > 0),

        CONSTRAINT CK_MenuItems_DisplayOrder
            CHECK (DisplayOrder > 0)
    );
END;
GO


-- ============================================================
-- 03. MENU LOOKUP INDEX
-- ============================================================

IF NOT EXISTS
(
    SELECT 1
    FROM sys.indexes
    WHERE object_id = OBJECT_ID(N'dbo.MenuItems')
      AND name = N'IX_MenuItems_Category_Active_Order'
)
BEGIN
    CREATE INDEX IX_MenuItems_Category_Active_Order
    ON dbo.MenuItems
    (
        CategoryId,
        IsActive,
        DisplayOrder
    );
END;
GO


-- ============================================================
-- 04. INSERT CATEGORIES AND CONFIRMED MENU ITEMS
-- ============================================================

SET XACT_ABORT ON;

BEGIN TRY
    BEGIN TRANSACTION;

    -- CATEGORY SEED

    INSERT INTO dbo.Categories
    (
        CategoryCode,
        CategoryName,
        DisplayOrder
    )
    SELECT
        Source.CategoryCode,
        Source.CategoryName,
        Source.DisplayOrder
    FROM
    (
        VALUES
            ('MC', N'Main Courses', 1),
            ('ST', N'Starters',     2),
            ('BV', N'Beverages',    3),
            ('DS', N'Desserts',     4)
    ) AS Source
    (
        CategoryCode,
        CategoryName,
        DisplayOrder
    )
    WHERE NOT EXISTS
    (
        SELECT 1
        FROM dbo.Categories AS Existing
        WHERE Existing.CategoryCode = Source.CategoryCode
    );


    -- MENU ITEM SEED
    -- All times below are stored in seconds.

    DECLARE @Seed TABLE
    (
        ItemCode VARCHAR(20) PRIMARY KEY,
        CategoryCode VARCHAR(20) NOT NULL,
        DisplayOrder SMALLINT NOT NULL,
        NameEn NVARCHAR(120) NOT NULL,
        NameTr NVARCHAR(120) NOT NULL,
        PriceUsd DECIMAL(10,2) NOT NULL,
        PreparationSeconds INT NOT NULL,
        ConsumptionSeconds INT NOT NULL
    );

    INSERT INTO @Seed
    (
        ItemCode,
        CategoryCode,
        DisplayOrder,
        NameEn,
        NameTr,
        PriceUsd,
        PreparationSeconds,
        ConsumptionSeconds
    )
    VALUES

    -- ========================================================
    -- MAIN COURSES | 20 ITEMS
    -- ========================================================

    ('MC-001', 'MC', 1, N'Classic Beef Burger', N'Klasik Dana Burger', 14.00, 240, 480),
    ('MC-002', 'MC', 2, N'Cheeseburger', N'Peynirli Burger', 15.00, 240, 480),
    ('MC-003', 'MC', 3, N'BBQ Bacon Burger', N'Barbekü Soslu Pastırmalı Burger', 18.00, 360, 600),
    ('MC-004', 'MC', 4, N'Crispy Chicken Burger', N'Çıtır Tavuk Burger', 14.00, 240, 480),
    ('MC-005', 'MC', 5, N'Chicken Schnitzel', N'Tavuk Şnitzel', 18.00, 360, 600),
    ('MC-006', 'MC', 6, N'BBQ Chicken Wings', N'Barbekü Soslu Tavuk Kanatları', 16.00, 600, 600),
    ('MC-007', 'MC', 7, N'Ribeye Steak', N'Antrikot Biftek', 32.00, 600, 960),
    ('MC-008', 'MC', 8, N'Beef Tenderloin', N'Dana Bonfile', 36.00, 600, 960),
    ('MC-009', 'MC', 9, N'Pepper Steak', N'Biber Soslu Biftek', 30.00, 480, 1080),
    ('MC-010', 'MC', 10, N'Spaghetti Bolognese', N'Kıymalı Spagetti', 12.00, 360, 720),
    ('MC-011', 'MC', 11, N'Fettuccine Alfredo', N'Kremalı Fettuccine Makarna', 14.00, 240, 720),
    ('MC-012', 'MC', 12, N'Penne Arrabbiata', N'Acılı Domates Soslu Penne', 14.00, 240, 600),
    ('MC-013', 'MC', 13, N'Lasagna Bolognese', N'Kıymalı Lazanya', 24.00, 480, 960),
    ('MC-014', 'MC', 14, N'Creamy Mushroom Risotto', N'Kremalı Mantarlı Risotto', 18.00, 480, 840),
    ('MC-015', 'MC', 15, N'Margherita Pizza', N'Margarita Pizza', 16.00, 360, 720),
    ('MC-016', 'MC', 16, N'Pepperoni Pizza', N'Pepperoni Pizza', 18.00, 360, 840),
    ('MC-017', 'MC', 17, N'Grilled Salmon', N'Izgara Somon', 22.00, 480, 960),
    ('MC-018', 'MC', 18, N'Fish and Chips', N'Çıtır Balık ve Patates Kızartması', 18.00, 300, 720),
    ('MC-019', 'MC', 19, N'Vegetable Stir-Fry', N'Tavada Sotelenmiş Sebzeler', 10.00, 360, 600),
    ('MC-020', 'MC', 20, N'Beef Noodles', N'Dana Etli Noodle', 20.00, 600, 720),

    -- ========================================================
    -- STARTERS | 20 ITEMS
    -- ========================================================

    ('ST-001', 'ST', 1, N'Tomato Soup', N'Domates Çorbası', 6.00, 120, 300),
    ('ST-002', 'ST', 2, N'Creamy Mushroom Soup', N'Kremalı Mantar Çorbası', 7.00, 180, 300),
    ('ST-003', 'ST', 3, N'French Onion Soup', N'Fransız Soğan Çorbası', 8.00, 240, 300),
    ('ST-004', 'ST', 4, N'Pumpkin Soup', N'Balkabağı Çorbası', 7.00, 180, 300),
    ('ST-005', 'ST', 5, N'Caesar Salad', N'Sezar Salatası', 9.00, 180, 240),
    ('ST-006', 'ST', 6, N'Greek Salad', N'Yunan Salatası', 8.00, 180, 240),
    ('ST-007', 'ST', 7, N'Caprese Salad', N'Mozzarellalı Domates Salatası', 9.00, 180, 240),
    ('ST-008', 'ST', 8, N'Garden Salad', N'Mevsim Salatası', 7.00, 120, 240),
    ('ST-009', 'ST', 9, N'Garlic Bread', N'Sarımsaklı Ekmek', 5.00, 120, 180),
    ('ST-010', 'ST', 10, N'Bruschetta', N'Domatesli Kızarmış Ekmek', 7.00, 180, 180),
    ('ST-011', 'ST', 11, N'Mozzarella Sticks', N'Çıtır Mozzarella Çubukları', 6.00, 180, 300),
    ('ST-012', 'ST', 12, N'Onion Rings', N'Çıtır Soğan Halkaları', 6.00, 180, 240),
    ('ST-013', 'ST', 13, N'French Fries', N'Patates Kızartması', 5.00, 180, 360),
    ('ST-014', 'ST', 14, N'Loaded Cheese Fries', N'Peynir Soslu Patates Kızartması', 8.00, 240, 480),
    ('ST-015', 'ST', 15, N'Stuffed Mushrooms', N'Peynir Dolgulu Fırın Mantar', 10.00, 300, 480),
    ('ST-016', 'ST', 16, N'Cheese Nachos', N'Peynirli Nachos', 8.00, 180, 420),
    ('ST-017', 'ST', 17, N'Crispy Calamari', N'Çıtır Kalamar', 12.00, 300, 480),
    ('ST-018', 'ST', 18, N'Shrimp Cocktail', N'Karides Kokteyli', 11.00, 180, 480),
    ('ST-019', 'ST', 19, N'Vegetable Spring Rolls', N'Sebzeli Çin Böreği', 8.00, 240, 480),
    ('ST-020', 'ST', 20, N'Hummus & Pita', N'Humus ve Pita Ekmeği', 7.00, 120, 360),

    -- ========================================================
    -- BEVERAGES | 16 ITEMS
    -- ========================================================

    ('BV-001', 'BV', 1, N'Still Water', N'Normal Su', 2.00, 10, 180),
    ('BV-002', 'BV', 2, N'Sparkling Water', N'Maden Suyu', 3.00, 10, 180),
    ('BV-003', 'BV', 3, N'Cola', N'Kola', 3.00, 15, 300),
    ('BV-004', 'BV', 4, N'Lemonade', N'Limonata', 4.00, 60, 360),
    ('BV-005', 'BV', 5, N'Iced Tea', N'Soğuk Çay', 4.00, 20, 360),
    ('BV-006', 'BV', 6, N'Fresh Orange Juice', N'Taze Portakal Suyu', 5.00, 60, 360),
    ('BV-007', 'BV', 7, N'Espresso', N'Espresso', 3.00, 45, 240),
    ('BV-008', 'BV', 8, N'Americano', N'Americano Kahve', 4.00, 60, 360),
    ('BV-009', 'BV', 9, N'Cappuccino', N'Cappuccino', 5.00, 120, 420),
    ('BV-010', 'BV', 10, N'Caffè Latte', N'Sütlü Latte', 5.00, 120, 420),
    ('BV-011', 'BV', 11, N'Iced Latte', N'Buzlu Latte', 5.00, 60, 420),
    ('BV-012', 'BV', 12, N'Black Tea', N'Siyah Çay', 3.00, 30, 360),
    ('BV-013', 'BV', 13, N'Green Tea', N'Yeşil Çay', 3.00, 60, 360),
    ('BV-014', 'BV', 14, N'Hot Chocolate', N'Sıcak Çikolata', 5.00, 120, 480),
    ('BV-015', 'BV', 15, N'Strawberry Milkshake', N'Çilekli Milkshake', 7.00, 180, 540),
    ('BV-016', 'BV', 16, N'Mango Smoothie', N'Mangolu Smoothie', 7.00, 180, 540),

    -- ========================================================
    -- DESSERTS | 16 ITEMS
    -- ========================================================

    ('DS-001', 'DS', 1, N'New York Cheesecake', N'New York Usulü Cheesecake', 7.00, 60, 360),
    ('DS-002', 'DS', 2, N'Strawberry Cheesecake', N'Çilekli Cheesecake', 8.00, 60, 360),
    ('DS-003', 'DS', 3, N'Red Velvet Cake', N'Kırmızı Kadife Pasta', 8.00, 60, 360),
    ('DS-004', 'DS', 4, N'Chocolate Fudge Cake', N'Yoğun Çikolatalı Pasta', 10.00, 120, 420),
    ('DS-005', 'DS', 5, N'Classic Tiramisu', N'Klasik Tiramisu', 8.00, 60, 420),
    ('DS-006', 'DS', 6, N'Panna Cotta', N'İtalyan Sütlü Tatlısı', 7.00, 60, 360),
    ('DS-007', 'DS', 7, N'Crème Brûlée', N'Karamelize Şekerli Krem Tatlısı', 9.00, 180, 420),
    ('DS-008', 'DS', 8, N'Profiteroles', N'Profiterol', 8.00, 120, 420),
    ('DS-009', 'DS', 9, N'Chocolate Lava Cake', N'Akışkan Çikolatalı Sufle', 10.00, 240, 360),
    ('DS-010', 'DS', 10, N'Chocolate Brownie', N'Çikolatalı Brownie', 7.00, 120, 360),
    ('DS-011', 'DS', 11, N'Brownie with Ice Cream', N'Dondurmalı Brownie', 9.00, 120, 480),
    ('DS-012', 'DS', 12, N'Chocolate Mousse', N'Çikolatalı Mus', 7.00, 60, 420),
    ('DS-013', 'DS', 13, N'Apple Pie', N'Elmalı Turta', 8.00, 180, 480),
    ('DS-014', 'DS', 14, N'Banana Split', N'Muzlu Dondurma Tabağı', 9.00, 180, 480),
    ('DS-015', 'DS', 15, N'Ice Cream Sundae', N'Soslu Dondurma Kupası', 7.00, 120, 420),
    ('DS-016', 'DS', 16, N'Fresh Fruit Bowl', N'Taze Meyve Tabağı', 6.00, 120, 360);


    -- Ensure the initial seed is complete.

    IF (SELECT COUNT(*) FROM @Seed) <> 72
    BEGIN
        THROW 51001, 'Menu seed must contain exactly 72 products.', 1;
    END;


    -- Ensure every product has a valid category.

    IF EXISTS
    (
        SELECT 1
        FROM @Seed AS Seed
        LEFT JOIN dbo.Categories AS Category
            ON Category.CategoryCode = Seed.CategoryCode
        WHERE Category.CategoryId IS NULL
    )
    BEGIN
        THROW 51002, 'One or more menu categories are missing.', 1;
    END;


    -- Insert only products not already present.
    -- Do not overwrite prices, durations or IsActive.

    INSERT INTO dbo.MenuItems
    (
        CategoryId,
        ItemCode,
        NameEn,
        NameTr,
        PriceUsd,
        PreparationSeconds,
        ConsumptionSeconds,
        DisplayOrder
    )
    SELECT
        Category.CategoryId,
        Seed.ItemCode,
        Seed.NameEn,
        Seed.NameTr,
        Seed.PriceUsd,
        Seed.PreparationSeconds,
        Seed.ConsumptionSeconds,
        Seed.DisplayOrder
    FROM @Seed AS Seed
    INNER JOIN dbo.Categories AS Category
        ON Category.CategoryCode = Seed.CategoryCode
    WHERE NOT EXISTS
    (
        SELECT 1
        FROM dbo.MenuItems AS Existing
        WHERE Existing.ItemCode = Seed.ItemCode
    );


    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0
    BEGIN
        ROLLBACK TRANSACTION;
    END;

    THROW;
END CATCH;
GO


-- ============================================================
-- 05. ACTIVE MENU VIEW
--
-- Used by Menu Catalog and New Order.
-- Hidden consumption duration is intentionally excluded.
-- ============================================================

CREATE OR ALTER VIEW dbo.vwActiveMenuCatalog
AS
    SELECT
        Item.MenuItemId,
        Item.ItemCode,
        Item.NameEn,
        Item.PriceUsd,
        Item.PreparationSeconds,
        Item.ImagePath,

        Category.CategoryId,
        Category.CategoryCode,
        Category.CategoryName,

        Category.DisplayOrder AS CategoryDisplayOrder,
        Item.DisplayOrder AS ItemDisplayOrder

    FROM dbo.MenuItems AS Item
    INNER JOIN dbo.Categories AS Category
        ON Category.CategoryId = Item.CategoryId

    WHERE Item.IsActive = 1;
GO


-- ============================================================
-- 06. VERIFICATION
-- ============================================================

-- Expected:
-- Main Courses = 20
-- Starters     = 20
-- Beverages    = 16
-- Desserts     = 16

SELECT
    Category.CategoryCode,
    Category.CategoryName,
    COUNT(Item.MenuItemId) AS ProductCount

FROM dbo.Categories AS Category
LEFT JOIN dbo.MenuItems AS Item
    ON Item.CategoryId = Category.CategoryId

GROUP BY
    Category.CategoryCode,
    Category.CategoryName,
    Category.DisplayOrder

ORDER BY
    Category.DisplayOrder;


-- Expected total: 72
-- Initial undecided count: 72

SELECT
    COUNT(*) AS TotalProducts,

    SUM(CASE WHEN IsActive = 1 THEN 1 ELSE 0 END)
        AS ActiveProducts,

    SUM(CASE WHEN IsActive = 0 THEN 1 ELSE 0 END)
        AS InactiveProducts,

    SUM(CASE WHEN IsActive IS NULL THEN 1 ELSE 0 END)
        AS UndecidedProducts

FROM dbo.MenuItems;


-- Example: inspect imported beverage records.

SELECT
    ItemCode,
    NameEn,
    PriceUsd,
    PreparationSeconds,
    ConsumptionSeconds

FROM dbo.MenuItems

WHERE ItemCode IN ('BV-001', 'BV-003', 'BV-007')

ORDER BY ItemCode;
GO
