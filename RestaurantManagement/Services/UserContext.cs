using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RestaurantManagement.Data;
using RestaurantManagement.Models;

namespace RestaurantManagement.Services;

public static class UserContext
{
    public const string HeaderName = "X-User-Id";

    public static async Task<User?> FindAsync(HttpRequest request, AppDbContext db)
    {
        if (!request.Headers.TryGetValue(HeaderName, out var values))
            return null;
        if (!int.TryParse(values.FirstOrDefault(), out var id))
            return null;

        return await db.Users
            .Include(u => u.Role)
            .Include(u => u.Customer)
            .FirstOrDefaultAsync(u => u.UserId == id && u.IsVerified);
    }

    public static async Task<(User? User, IActionResult? Error)> RequireAsync(HttpRequest request, AppDbContext db)
    {
        var user = await FindAsync(request, db);
        if (user == null)
            return (null, new UnauthorizedObjectResult(new { success = false, message = "Please log in again." }));
        return (user, null);
    }

    public static bool IsAdmin(User user) => user.Role.RoleName == "Admin";

    public static async Task<bool> CanOpenAdminAsync(AppDbContext db, User user)
    {
        if (IsAdmin(user))
            return true;

        return await db.PanelAccesses.AnyAsync(a =>
            a.Panel.IsActive &&
            a.Panel.PanelName != "Customer Panel" &&
            (a.UserId == user.UserId || a.RoleId == user.RoleId));
    }
}
