using Microsoft.EntityFrameworkCore;
using RestaurantManagement.Data;
using RestaurantManagement.DTOs;
using RestaurantManagement.Models;

namespace RestaurantManagement.Services;

public interface IMenuItemService
{
    Task<List<object>> ViewMenuItemsAsync(string? search, bool includeUnavailable);
    Task<List<object>> ViewCategoriesAsync();
    Task<(bool Ok, string Message, MenuItem? Item)> AddMenuItemAsync(MenuWriteRequest request);
    Task<(bool Ok, string Message)> UpdateMenuItemAsync(int itemId, MenuWriteRequest request);
    Task<(bool Ok, string Message)> DeleteMenuItemAsync(int itemId, int adminUserId, string? otpCode);
}

public class MenuItemService : IMenuItemService
{
    private readonly AppDbContext _db;
    private readonly IVerificationService _verification;

    public MenuItemService(AppDbContext db, IVerificationService verification)
    {
        _db = db;
        _verification = verification;
    }

    public async Task<List<object>> ViewMenuItemsAsync(string? search, bool includeUnavailable)
    {
        var query = _db.MenuItems.Include(m => m.Category).AsQueryable();
        if (!includeUnavailable)
            query = query.Where(m => m.IsAvailable);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(m => m.ItemName.Contains(term) || m.Category.CategoryName.Contains(term));
        }

        var rows = await query.OrderBy(m => m.Category.CategoryName).ThenBy(m => m.ItemName).ToListAsync();
        return rows.Select(m => (object)new
        {
            m.ItemId,
            m.ItemName,
            m.CategoryId,
            categoryName = m.Category.CategoryName,
            m.Price,
            m.ImageUrl,
            m.IsAvailable
        }).ToList();
    }

    public async Task<List<object>> ViewCategoriesAsync()
    {
        var rows = await _db.MenuCategories.OrderBy(c => c.CategoryName).ToListAsync();
        return rows.Select(c => (object)new { c.CategoryId, c.CategoryName }).ToList();
    }

    public async Task<(bool Ok, string Message, MenuItem? Item)> AddMenuItemAsync(MenuWriteRequest request)
    {
        var name = request.ItemName.Trim();
        if (name.Length < 2)
            return (false, "Item name is required.", null);
        if (request.Price < 0)
            return (false, "Price cannot be negative.", null);
        if (!await _db.MenuCategories.AnyAsync(c => c.CategoryId == request.CategoryId))
            return (false, "Choose a valid category.", null);

        var item = new MenuItem
        {
            ItemName = name,
            CategoryId = request.CategoryId,
            Price = request.Price,
            ImageUrl = string.IsNullOrWhiteSpace(request.ImageUrl) ? null : request.ImageUrl.Trim(),
            IsAvailable = request.IsAvailable
        };
        _db.MenuItems.Add(item);
        await _db.SaveChangesAsync();
        return (true, "Menu item added.", item);
    }

    public async Task<(bool Ok, string Message)> UpdateMenuItemAsync(int itemId, MenuWriteRequest request)
    {
        var item = await _db.MenuItems.FirstOrDefaultAsync(m => m.ItemId == itemId);
        if (item == null)
            return (false, "Menu item not found.");

        var name = request.ItemName.Trim();
        if (name.Length < 2)
            return (false, "Item name is required.");
        if (request.Price < 0)
            return (false, "Price cannot be negative.");
        if (!await _db.MenuCategories.AnyAsync(c => c.CategoryId == request.CategoryId))
            return (false, "Choose a valid category.");

        item.ItemName = name;
        item.CategoryId = request.CategoryId;
        item.Price = request.Price;
        item.ImageUrl = string.IsNullOrWhiteSpace(request.ImageUrl) ? null : request.ImageUrl.Trim();
        item.IsAvailable = request.IsAvailable;
        await _db.SaveChangesAsync();
        return (true, "Menu item updated. A price change is stored by the database trigger.");
    }

    public async Task<(bool Ok, string Message)> DeleteMenuItemAsync(int itemId, int adminUserId, string? otpCode)
    {
        if (!await _verification.VerifyOtpAsync(adminUserId, otpCode ?? ""))
            return (false, "Enter the OTP sent to your email before deleting a menu item.");

        var item = await _db.MenuItems.FirstOrDefaultAsync(m => m.ItemId == itemId);
        if (item == null)
            return (false, "Menu item not found.");

        var ordered = await _db.OrderDetails.AnyAsync(d => d.ItemId == itemId);
        if (ordered)
            return (false, "This item is already on an order. Mark it unavailable instead of deleting it.");

        _db.MenuItems.Remove(item);
        await _db.SaveChangesAsync();
        return (true, "Menu item deleted.");
    }
}
