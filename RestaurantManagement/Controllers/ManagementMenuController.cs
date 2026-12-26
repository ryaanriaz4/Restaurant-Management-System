using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RestaurantManagement.Data;

namespace RestaurantManagement.Controllers;

[ApiController]
[Route("api/management/menu")]
[Authorize(AuthenticationSchemes = KhayyamAdminSession.Scheme)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ManagementMenuController(AppDbContext db) : ControllerBase
{
    public sealed record AddDishRequest(
        string? ItemName,
        int CategoryId,
        decimal? Price,
        bool? IsAvailable,
        string? ImageUrl = null);

    public sealed record UpdateDishRequest(
        decimal? Price,
        bool? IsAvailable,
        decimal? OriginalPrice,
        bool? OriginalAvailability);

    [HttpGet]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
    {
        if (!await IsAdminAsync(cancellationToken))
            return Forbid(KhayyamAdminSession.Scheme);

        var categories = await db.MenuCategories
            .AsNoTracking()
            .OrderBy(category => category.CategoryName)
            .Select(category => new
            {
                category.CategoryId,
                category.CategoryName
            })
            .ToListAsync(cancellationToken);

        var items = await db.MenuItems
            .AsNoTracking()
            .OrderBy(item => item.Category.CategoryName)
            .ThenBy(item => item.ItemName)
            .Select(item => new
            {
                item.ItemId,
                item.ItemName,
                item.Price,
                item.IsAvailable,
                categoryName = item.Category.CategoryName
            })
            .ToListAsync(cancellationToken);

        return Ok(new { categories, items });
    }

    [AllowAnonymous]
    [HttpGet("public-items")]
    public async Task<IActionResult> PublicItems(CancellationToken cancellationToken)
    {
        var items = await db.MenuItems
            .AsNoTracking()
            .Where(item => item.IsAvailable)
            .OrderBy(item => item.Category.CategoryName)
            .ThenBy(item => item.ItemName)
            .Select(item => new
            {
                item.ItemId,
                item.ItemName,
                item.CategoryId,
                categoryName = item.Category.CategoryName,
                item.Price,
                item.ImageUrl,
                item.IsAvailable
            })
            .ToListAsync(cancellationToken);

        return Ok(items);
    }

    [HttpPost]
    [Consumes("application/json")]
    public async Task<IActionResult> Add(
        AddDishRequest request,
        CancellationToken cancellationToken)
    {
        if (!await IsAdminAsync(cancellationToken))
            return Forbid(KhayyamAdminSession.Scheme);

        var name = request.ItemName?.Trim() ?? "";

        if (name.Length is < 1 or > 100)
        {
            return BadRequest(new
            {
                message = "Enter a dish name of up to 100 characters."
            });
        }

        if (request.Price is not decimal price
            || !ValidPrice(price)
            || request.IsAvailable is not bool isAvailable)
        {
            return BadRequest(new
            {
                message = "Enter a valid price and choose the availability."
            });
        }

        var imageUrl = request.ImageUrl?.Trim();

        if (string.IsNullOrEmpty(imageUrl))
        {
            imageUrl = null;
        }
        else if (imageUrl.Length > 250
            || !Uri.TryCreate(imageUrl, UriKind.Absolute, out var imageUri)
            || imageUri.Scheme != Uri.UriSchemeHttps
            || string.IsNullOrEmpty(imageUri.Host)
            || !string.IsNullOrEmpty(imageUri.UserInfo))
        {
            return BadRequest(new
            {
                message = "Enter a direct HTTPS image URL of 250 characters or fewer."
            });
        }

        var categoryExists = await db.MenuCategories.AnyAsync(
            category => category.CategoryId == request.CategoryId,
            cancellationToken);

        if (!categoryExists)
        {
            return BadRequest(new
            {
                message = "Choose an existing menu category."
            });
        }

        // Set availability explicitly so an unavailable dish is saved as false.
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO dbo.MenuItem (CategoryId, ItemName, Price, IsAvailable, ImageUrl)
            VALUES ({request.CategoryId}, {name}, {price}, {isAvailable}, {imageUrl})
            """, cancellationToken);

        return StatusCode(StatusCodes.Status201Created, new
        {
            message = "Dish added."
        });
    }

    [HttpPut("{itemId:int}")]
    [Consumes("application/json")]
    public async Task<IActionResult> Update(
        int itemId,
        UpdateDishRequest request,
        CancellationToken cancellationToken)
    {
        if (!await IsAdminAsync(cancellationToken))
            return Forbid(KhayyamAdminSession.Scheme);

        if (request.Price is not decimal price
            || request.OriginalPrice is not decimal originalPrice
            || request.IsAvailable is not bool isAvailable
            || request.OriginalAvailability is not bool originalAvailability
            || !ValidPrice(price)
            || !ValidPrice(originalPrice))
        {
            return BadRequest(new
            {
                message = "Enter a valid price and choose the availability."
            });
        }

        var updated = await db.MenuItems
            .Where(item => item.ItemId == itemId
                && item.Price == originalPrice
                && item.IsAvailable == originalAvailability)
            .ExecuteUpdateAsync(update => update
                .SetProperty(item => item.Price, price)
                .SetProperty(item => item.IsAvailable, isAvailable),
                cancellationToken);

        if (updated == 0)
        {
            return Conflict(new
            {
                message = "This dish has changed. Refresh the menu before saving again."
            });
        }

        return Ok(new { message = "Dish updated." });
    }

    private static bool ValidPrice(decimal price)
    {
        return price >= 0
            && price <= 99999999.99m
            && decimal.Round(price, 2) == price;
    }

    private async Task<bool> IsAdminAsync(CancellationToken cancellationToken)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)
            || userId <= 0)
        {
            return false;
        }

        return await db.Users.AnyAsync(
            user => user.UserId == userId
                && user.IsVerified
                && user.Role.RoleName == "Admin",
            cancellationToken);
    }
}