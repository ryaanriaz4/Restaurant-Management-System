USE [RestaurantManagementSystem];
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @Catalog TABLE (
    CategoryName nvarchar(100) NOT NULL,
    ItemName nvarchar(100) NOT NULL PRIMARY KEY,
    Price decimal(10,2) NOT NULL
);

INSERT @Catalog (CategoryName, ItemName, Price)
VALUES
    (N'Starters', N'Dynamite Prawns', 1250.00),
    (N'Starters', N'Chicken Wings', 850.00),
    (N'Starters', N'Finger Fish', 950.00),
    (N'Starters', N'Mozzarella Sticks', 650.00),
    (N'Starters', N'Supreme Nachos', 1100.00),
    (N'Starters', N'Hot & Sour Soup', 450.00),
    (N'Breakfast', N'Halwa Puri', 550.00),
    (N'Breakfast', N'Lahori Channay', 450.00),
    (N'Breakfast', N'Omelette Special', 350.00),
    (N'Breakfast', N'French Toast', 450.00),
    (N'Breakfast', N'English Breakfast Platter', 950.00),
    (N'Breakfast', N'Fresh Juice', 350.00),
    (N'Desi Items', N'Chicken Karahi', 1450.00),
    (N'Desi Items', N'Mutton Karahi', 1950.00),
    (N'Desi Items', N'Butter Chicken Handi', 1350.00),
    (N'Desi Items', N'Biryani', 550.00),
    (N'Desi Items', N'Nihari', 750.00),
    (N'Desi Items', N'Achari Handi', 1450.00),
    (N'Chinese Food', N'Chicken Manchurian', 950.00),
    (N'Chinese Food', N'Chicken Chow Mein', 750.00),
    (N'Chinese Food', N'Egg Fried Rice', 650.00),
    (N'Chinese Food', N'Kung Pao Chicken', 950.00),
    (N'Chinese Food', N'Hot & Sour Chicken', 850.00),
    (N'Chinese Food', N'Chili Dry Beef', 1050.00),
    (N'Grill & BBQ', N'Tomahawk Steak', 9500.00),
    (N'Grill & BBQ', N'Rack of Lamb', 6500.00),
    (N'Grill & BBQ', N'Wagyu Ribeye', 12000.00),
    (N'Grill & BBQ', N'BBQ Platter Royale', 5500.00),
    (N'Seafood', N'Grilled Lobster', 7500.00),
    (N'Seafood', N'Pan-Seared Salmon', 3950.00),
    (N'Seafood', N'King Prawns Masala', 3500.00),
    (N'Seafood', N'Grilled Octopus', 3200.00),
    (N'Desserts', N'Chocolate Lava Cake', 550.00),
    (N'Desserts', N'Kheer Special', 350.00),
    (N'Desserts', N'Gulab Jamun', 350.00),
    (N'Desserts', N'Cheese Cake', 650.00),
    (N'Desserts', N'Kunafa', 750.00),
    (N'Desserts', N'Brownie with Ice Cream', 550.00),
    (N'Beverages', N'Fresh Lime', 250.00),
    (N'Beverages', N'Mint Margarita', 350.00),
    (N'Beverages', N'Cappuccino', 350.00),
    (N'Beverages', N'Cold Coffee', 350.00),
    (N'Beverages', N'Soft Drinks', 150.00),
    (N'Beverages', N'Mineral Water', 100.00);

BEGIN TRANSACTION;

INSERT dbo.MenuCategory (CategoryName)
SELECT DISTINCT source.CategoryName
FROM @Catalog AS source
WHERE NOT EXISTS (
    SELECT 1 FROM dbo.MenuCategory AS category WITH (UPDLOCK, HOLDLOCK)
    WHERE category.CategoryName = source.CategoryName
);

-- Preserve item IDs, availability, and current photo URLs.
-- Categories and prices are taken from the supplied menu.
UPDATE existing
SET existing.CategoryId = category.CategoryId,
    existing.Price = source.Price
FROM dbo.MenuItem AS existing
INNER JOIN @Catalog AS source ON source.ItemName = existing.ItemName
INNER JOIN dbo.MenuCategory AS category ON category.CategoryName = source.CategoryName
WHERE existing.CategoryId <> category.CategoryId OR existing.Price <> source.Price;

INSERT dbo.MenuItem (CategoryId, ItemName, Price, IsAvailable)
SELECT category.CategoryId, source.ItemName, source.Price, 1
FROM @Catalog AS source
INNER JOIN dbo.MenuCategory AS category ON category.CategoryName = source.CategoryName
WHERE NOT EXISTS (
    SELECT 1 FROM dbo.MenuItem AS existing WITH (UPDLOCK, HOLDLOCK)
    WHERE existing.ItemName = source.ItemName
);

COMMIT TRANSACTION;

SELECT category.CategoryName, existing.ItemId, existing.ItemName, existing.Price, existing.IsAvailable
FROM dbo.MenuItem AS existing
INNER JOIN dbo.MenuCategory AS category ON category.CategoryId = existing.CategoryId
INNER JOIN @Catalog AS source ON source.ItemName = existing.ItemName
ORDER BY category.CategoryName, existing.ItemName;
