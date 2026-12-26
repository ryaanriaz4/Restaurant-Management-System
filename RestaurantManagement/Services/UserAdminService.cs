using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using RestaurantManagement.Data;
using RestaurantManagement.DTOs;
using RestaurantManagement.Models;

namespace RestaurantManagement.Services;

public interface IUserAdminService
{
    Task<List<object>> ListAsync(string? search);
    Task<List<object>> RolesAsync();
    Task<(bool Ok, string Message)> CreateAsync(CreateUserRequest request);
    Task<(bool Ok, string Message)> ChangeRoleAsync(int userId, int adminUserId, ChangeRoleRequest request);
}

public class UserAdminService : IUserAdminService
{
    private readonly AppDbContext _db;
    private readonly IVerificationService _verification;
    private readonly PasswordHasher<User> _hasher = new();

    public UserAdminService(AppDbContext db, IVerificationService verification)
    {
        _db = db;
        _verification = verification;
    }

    public async Task<List<object>> ListAsync(string? search)
    {
        var query = _db.Users.Include(u => u.Role).Include(u => u.Customer).AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(u => u.FullName.Contains(term) || u.Email.Contains(term));
        }

        var rows = await query.OrderBy(u => u.FullName).Take(200).ToListAsync();
        return rows.Select(u => (object)new
        {
            u.UserId,
            u.FullName,
            u.Email,
            u.IsVerified,
            u.CreatedAt,
            u.RoleId,
            roleName = u.Role.RoleName,
            phone = u.Customer?.Phone
        }).ToList();
    }

    public async Task<List<object>> RolesAsync()
    {
        var roles = await _db.Roles.OrderBy(r => r.RoleName).ToListAsync();
        return roles.Select(r => (object)new { r.RoleId, r.RoleName }).ToList();
    }

    public async Task<(bool Ok, string Message)> CreateAsync(CreateUserRequest request)
    {
        var email = request.Email.Trim().ToLower();
        var name = request.FullName.Trim();
        if (name.Length < 2 || email.Length < 5 || request.Password.Length < 6)
            return (false, "Name, a valid email, and a password of at least 6 characters are required.");
        if (await _db.Users.AnyAsync(u => u.Email == email))
            return (false, "That email is already registered.");

        var role = await _db.Roles.FirstOrDefaultAsync(r => r.RoleName == request.RoleName);
        if (role == null)
            return (false, "Choose Admin, Staff, or Customer.");

        var user = new User
        {
            RoleId = role.RoleId,
            FullName = name,
            Email = email,
            IsVerified = true,
            CreatedAt = DateTime.Now
        };
        user.PasswordHash = _hasher.HashPassword(user, request.Password);
        _db.Users.Add(user);
        await _db.SaveChangesAsync();

        if (role.RoleName == "Customer")
        {
            _db.Customers.Add(new Customer
            {
                UserId = user.UserId,
                Phone = string.IsNullOrWhiteSpace(request.Phone) ? null : request.Phone.Trim(),
                OnboardingDone = false
            });
            await _db.SaveChangesAsync();
        }

        return (true, "User created and marked verified so they can log in.");
    }

    public async Task<(bool Ok, string Message)> ChangeRoleAsync(int userId, int adminUserId, ChangeRoleRequest request)
    {
        if (!await _verification.VerifyOtpAsync(adminUserId, request.OtpCode))
            return (false, "Enter the OTP sent to your email before changing a role.");

        var user = await _db.Users.Include(u => u.Customer).FirstOrDefaultAsync(u => u.UserId == userId);
        if (user == null)
            return (false, "User not found.");
        if (user.UserId == adminUserId)
            return (false, "You cannot change your own role.");

        var role = await _db.Roles.FirstOrDefaultAsync(r => r.RoleName == request.RoleName);
        if (role == null)
            return (false, "Choose Admin, Staff, or Customer.");

        user.RoleId = role.RoleId;
        if (role.RoleName == "Customer" && user.Customer == null)
        {
            _db.Customers.Add(new Customer { UserId = user.UserId, OnboardingDone = false });
        }
        await _db.SaveChangesAsync();
        return (true, "Role updated.");
    }
}
