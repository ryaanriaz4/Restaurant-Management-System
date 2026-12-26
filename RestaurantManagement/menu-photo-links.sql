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
(N'Achari Handi', N'/images/achari%20handi%20pic.jpeg'),
(N'Chili Dry Beef', N'/images/beef%20chilli%20pic.jpeg'),
(N'Beef Seekh Karahi', N'/images/beef%20sekh%20karahi%20pic.jpeg'),
(N'English Breakfast Platter', N'/images/breakfast%20platter%20pic.png'),
(N'Brownie with Ice Cream', N'/images/brownie%20pic.jpg'),
(N'Butter Chicken Handi', N'/images/butter%20chicken.jpeg'),
(N'Butter Naan', N'/images/butter%20naan%20pic.jpeg'),
(N'Cappuccino', N'/images/Cappuccino%20pic.jpg'),
(N'Lahori Channay', N'/images/chane%20pic.jpeg'),
(N'Cheese Cake', N'/images/cheesecake%20pic.jpg'),
(N'Chicken Karahi', N'/images/chicken%20karahi%20pic.jpeg'),
(N'Chicken Tikka Masala', N'/images/chicken%20tikka%20masala%20pic.png'),
(N'Chicken Wings', N'/images/chicken%20wings%20pic.png'),
(N'Biryani', N'/images/Chicken-biryani%20pic.jpg'),
(N'Chicken Biryani', N'/images/Chicken-biryani%20pic.jpg'),
(N'Hot & Sour Chicken', N'/images/chinese%20hot%20and%20sour%20pic.jpg'),
(N'Chicken Chow Mein', N'/images/chow%20mein%20pic.webp'),
(N'Daal Makhani', N'/images/daal%20makhni%20pic.png'),
(N'Dynamite Prawns', N'/images/Dynamite%20Prawns%20pic.png'),
(N'Omelette Special', N'/images/egg%20pic.jpeg'),
(N'Finger Fish', N'/images/finger%20fish.jpg'),
(N'French Toast', N'/images/french%20toast%20pic.jpeg'),
(N'Egg Fried Rice', N'/images/fried%20rice%20pic.jpeg'),
(N'Garlic Naan', N'/images/garlic%20naan%20pic.jpeg'),
(N'Gulab Jamun', N'/images/gulab%20jamun%20pic.jpg'),
(N'Halwa Puri', N'/images/halwa%20puri%20pic.jpeg'),
(N'Hot & Sour Soup', N'/images/hot%20and%20sour%20pic.jpeg'),
(N'Cold Coffee', N'/images/iced%20coffee.webp'),
(N'Fresh Juice', N'/images/juice%20pic.jpeg'),
(N'Kashmiri Chai', N'/images/kashamiri%20chai.png'),
(N'Kheer Special', N'/images/kheer%20pic.jpg'),
(N'Kunafa', N'/images/kunafa%20pic.jpg'),
(N'Kung Pao Chicken', N'/images/kung%20pao%20pic.jpeg'),
(N'Lachha Paratha', N'/images/lacha%20paratha.png'),
(N'Chocolate Lava Cake', N'/images/lava%20cake%20pic.jpg'),
(N'Fresh Lime', N'/images/lime%20pic.jpeg'),
(N'Chicken Manchurian', N'/images/manchurian%20pic.jpeg'),
(N'Mozzarella Sticks', N'/images/sticks%20pic.jpg'),
(N'Supreme Nachos', N'/images/nachos%20pic.jpg'),
(N'Mutton Karahi', N'/images/Mutton%20karahi%20pic.webp'),
(N'Nihari', N'/images/nihari%20pic.jpeg'),
(N'Grilled Lobster', N'/images/lobster%20pic.jpg'),
(N'Pan-Seared Salmon', N'/images/salmon%20pic.jpg'),
(N'Grilled Octopus', N'/images/octopus%20pic.jpeg'),
(N'Mint Margarita', N'/images/mint%20pic.jpeg'),
(N'Mineral Water', N'/images/water%20pic.jpeg');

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
