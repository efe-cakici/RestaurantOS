
-- ============================================================
-- RESTAURANTOS | INITIAL MENU ACTIVATION
-- Database: RestaurantOS
-- Version: 1.0
--
-- Expected:
-- Total    : 72
-- Active   : 62
-- Inactive : 10
--
-- Changes only: dbo.MenuItems.IsActive
-- No products are deleted.
-- Prices and durations remain unchanged.
--
-- One-time setup:
-- If activation was later changed in Settings,
-- rerunning this script will NOT overwrite those choices.
-- ============================================================

USE [RestaurantOS];
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;

BEGIN TRY
    BEGIN TRANSACTION;

    -- 01. Initial inactive product list

    DECLARE @InactiveItems TABLE
    (
        ItemCode VARCHAR(20) NOT NULL PRIMARY KEY
    );

    INSERT INTO @InactiveItems (ItemCode)
    VALUES
        ('MC-003'),  -- BBQ Bacon Burger
        ('MC-009'),  -- Pepper Steak
        ('MC-011'),  -- Fettuccine Alfredo
        ('MC-014'),  -- Creamy Mushroom Risotto
        ('MC-019'),  -- Vegetable Stir-Fry
        ('MC-020'),  -- Beef Noodles
        ('ST-003'),  -- French Onion Soup
        ('ST-004'),  -- Pumpkin Soup
        ('ST-006'),  -- Greek Salad
        ('ST-007');  -- Caprese Salad


    -- 02. Validate total product count.
    -- Lock the small menu table during initial setup.

    DECLARE @TotalProducts INT;

    SELECT @TotalProducts = COUNT(*)
    FROM dbo.MenuItems WITH (TABLOCKX, HOLDLOCK);

    IF @TotalProducts <> 72
    BEGIN
        THROW 51001,
            'Expected exactly 72 menu products. No changes made.',
            1;
    END;


    -- 03. Validate all 10 inactive codes exist.

    IF EXISTS
    (
        SELECT 1
        FROM @InactiveItems AS Selected
        WHERE NOT EXISTS
        (
            SELECT 1
            FROM dbo.MenuItems AS Item
            WHERE Item.ItemCode = Selected.ItemCode
        )
    )
    BEGIN
        THROW 51002,
            'One or more inactive product codes do not exist.',
            1;
    END;


    -- 04. Protect future activation choices.
    -- Apply only when all 72 items are undecided (NULL).
    -- If already configured, accept only an exact match.

    IF EXISTS
    (
        SELECT 1
        FROM dbo.MenuItems
        WHERE IsActive IS NOT NULL
    )
    BEGIN
        IF EXISTS
        (
            SELECT 1
            FROM dbo.MenuItems AS Item
            LEFT JOIN @InactiveItems AS Selected
                ON Selected.ItemCode = Item.ItemCode
            WHERE Item.IsActive IS NULL
               OR Item.IsActive <>
                    CASE
                        WHEN Selected.ItemCode IS NULL
                            THEN CAST(1 AS BIT)
                        ELSE CAST(0 AS BIT)
                    END
        )
        BEGIN
            THROW 51003,
                'Activation was already customized. Existing choices were preserved.',
                1;
        END;

        PRINT 'Initial activation already matches. No changes needed.';
    END
    ELSE
    BEGIN

        -- 05. Initial activation.
        -- Listed products become Inactive.
        -- All other products become Active.

        UPDATE Item
        SET Item.IsActive =
            CASE
                WHEN Selected.ItemCode IS NOT NULL
                    THEN CAST(0 AS BIT)
                ELSE CAST(1 AS BIT)
            END
        FROM dbo.MenuItems AS Item
        LEFT JOIN @InactiveItems AS Selected
            ON Selected.ItemCode = Item.ItemCode;

        IF @@ROWCOUNT <> 72
        BEGIN
            THROW 51004,
                'Unexpected update count. Activation cancelled.',
                1;
        END;

        PRINT 'Initial menu activation applied.';
    END;


    -- 06. Validate final activation counts.

    IF
    (
        SELECT COUNT(*)
        FROM dbo.MenuItems
        WHERE IsActive = 1
    ) <> 62
    OR
    (
        SELECT COUNT(*)
        FROM dbo.MenuItems
        WHERE IsActive = 0
    ) <> 10
    OR EXISTS
    (
        SELECT 1
        FROM dbo.MenuItems
        WHERE IsActive IS NULL
    )
    BEGIN
        THROW 51005,
            'Activation verification failed. Changes rolled back.',
            1;
    END;

    COMMIT TRANSACTION;

END TRY
BEGIN CATCH

    IF @@TRANCOUNT > 0
        ROLLBACK TRANSACTION;

    THROW;

END CATCH;
GO


-- ============================================================
-- 07. VERIFICATION
-- ============================================================

SELECT
    COUNT(*) AS TotalProducts,

    SUM(CASE WHEN IsActive = 1 THEN 1 ELSE 0 END)
        AS ActiveProducts,

    SUM(CASE WHEN IsActive = 0 THEN 1 ELSE 0 END)
        AS InactiveProducts,

    SUM(CASE WHEN IsActive IS NULL THEN 1 ELSE 0 END)
        AS UndecidedProducts

FROM dbo.MenuItems;


-- Inactive product list

SELECT
    ItemCode,
    NameEn,
    PriceUsd,
    IsActive

FROM dbo.MenuItems

WHERE IsActive = 0

ORDER BY ItemCode;


-- Active Menu Catalog count

SELECT COUNT(*) AS VisibleMenuProducts
FROM dbo.vwActiveMenuCatalog;
GO
