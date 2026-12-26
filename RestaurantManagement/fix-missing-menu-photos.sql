USE [RestaurantManagementSystem];
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @Photos TABLE (
    ItemName nvarchar(100) NOT NULL PRIMARY KEY,
    ImageUrl nvarchar(250) NOT NULL
);

INSERT INTO @Photos (ItemName, ImageUrl)
VALUES
(N'Mango Lassi', N'/images/mango%20lassi.jpeg'),
(N'Sweet Lassi', N'/images/sweet%20lassi.webp'),
(N'Soft Drinks', N'/images/soft%20drink%20pic.png'),
(N'Roghni Naan', N'/images/roghni%20naan.jpeg'),
(N'Samosa', N'/images/samosa%20pic.png'),
(N'Seekh Kebab', N'/images/seekh%20kabab.png');

BEGIN TRANSACTION;

UPDATE item
SET item.ImageUrl = photo.ImageUrl
FROM dbo.MenuItem AS item
JOIN @Photos AS photo
    ON LTRIM(RTRIM(item.ItemName)) = photo.ItemName
WHERE ISNULL(item.ImageUrl, N'') <> photo.ImageUrl;

SELECT @@ROWCOUNT AS PhotosUpdated;

COMMIT TRANSACTION;

SELECT
    photo.ItemName,
    photo.ImageUrl,
    CASE WHEN item.ItemId IS NULL THEN N'Dish name not found'
         ELSE N'Linked'
    END AS LinkStatus
FROM @Photos AS photo
LEFT JOIN dbo.MenuItem AS item
    ON LTRIM(RTRIM(item.ItemName)) = photo.ItemName
ORDER BY photo.ItemName;
