USE [RestaurantManagementSystem];
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @Photos TABLE (
    ItemId int PRIMARY KEY,
    ItemName nvarchar(100) NOT NULL,
    ImageUrl nvarchar(250) NOT NULL
);

INSERT INTO @Photos (ItemId, ItemName, ImageUrl)
VALUES
(1, N'Samosa', N'/images/menu-fast-9B1142448D1A80C1-640x480.jpg'),
(4, N'Seekh Kebab', N'/images/menu-fast-06086C25C1336C95-640x480.jpg'),
(9, N'Mango Lassi', N'/images/mango%20lassi.jpeg'),
(58, N'Peach Iced Tea', N'/images/peach%20ice%20tea%20pic.jpg'),
(60, N'Rose Milk', N'/images/rose%20tea.jpeg'),
(61, N'Sweet Lassi', N'/images/sweet%20lassi.webp'),
(59, N'Roghni Naan', N'/images/roghni%20naan.jpeg'),
(62, N'Tandoori Roti', N'/images/menu-fast-22331B5F06BE8D7D-640x480.jpg'),
(25, N'Soft Drinks', N'/images/soft%20drink%20pic.png'),
(43, N'BBQ Platter Royale', N'/images/platter%20pic.webp'),
(44, N'Rack of Lamb', N'/images/rack%20of%20lamb%20pic.jpg'),
(45, N'Tomahawk Steak', N'/images/tomahawk%20steak.jpeg'),
(46, N'Wagyu Ribeye', N'/images/Wagyu%20Ribeye%20Steak.jpg'),
(49, N'King Prawns Masala', N'/images/menu-fast-CA61BC4332675ED5-640x480.jpg');

BEGIN TRANSACTION;

UPDATE item
SET item.ImageUrl = photo.ImageUrl
FROM dbo.MenuItem AS item
JOIN @Photos AS photo
    ON item.ItemId = photo.ItemId AND item.ItemName = photo.ItemName
WHERE NULLIF(LTRIM(RTRIM(item.ImageUrl)), N'') IS NULL;

SELECT @@ROWCOUNT AS PhotosLinked;

COMMIT TRANSACTION;

SELECT
    photo.ItemName,
    item.ImageUrl AS SavedImageUrl,
    CASE
        WHEN item.ItemId IS NULL THEN N'Dish did not match'
        WHEN item.ImageUrl = photo.ImageUrl THEN N'Linked'
        ELSE N'Existing photo kept'
    END AS LinkStatus
FROM @Photos AS photo
LEFT JOIN dbo.MenuItem AS item
    ON item.ItemId = photo.ItemId AND item.ItemName = photo.ItemName
ORDER BY photo.ItemName;
