using Microsoft.EntityFrameworkCore;
using RestaurantManagement.Data;
using RestaurantManagement.DTOs;
using RestaurantManagement.Models;

namespace RestaurantManagement.Services;

public interface IPanelAdminService
{
    Task<List<object>> ListAsync();
    Task<(bool Ok, string Message)> CreateAsync(PanelWriteRequest request);
    Task<(bool Ok, string Message)> UpdateAsync(int panelId, PanelWriteRequest request);
    Task<(bool Ok, string Message)> GrantAsync(PanelAccessRequest request);
    Task<(bool Ok, string Message)> RemoveAsync(int accessId, int adminUserId, string? otpCode);
}

public class PanelAdminService : IPanelAdminService
{
    private readonly AppDbContext _db;
    private readonly IVerificationService _verification;

    public PanelAdminService(AppDbContext db, IVerificationService verification)
    {
        _db = db;
        _verification = verification;
    }

    public async Task<List<object>> ListAsync()
    {
        var panels = await _db.Panels
            .Include(p => p.PanelAccesses).ThenInclude(a => a.Role)
            .Include(p => p.PanelAccesses).ThenInclude(a => a.User)
            .OrderBy(p => p.PanelName)
            .ToListAsync();

        return panels.Select(p => (object)new
        {
            p.PanelId,
            p.PanelName,
            p.IsActive,
            access = p.PanelAccesses.Select(a => new
            {
                a.AccessId,
                a.RoleId,
                roleName = a.Role?.RoleName,
                a.UserId,
                userName = a.User?.FullName,
                userEmail = a.User?.Email
            })
        }).ToList();
    }

    public async Task<(bool Ok, string Message)> CreateAsync(PanelWriteRequest request)
    {
        var name = request.PanelName.Trim();
        if (name.Length < 3)
            return (false, "Panel name is required.");
        if (await _db.Panels.AnyAsync(p => p.PanelName == name))
            return (false, "A panel with that name already exists.");

        _db.Panels.Add(new Panel { PanelName = name, IsActive = request.IsActive });
        await _db.SaveChangesAsync();
        return (true, "Panel created.");
    }

    public async Task<(bool Ok, string Message)> UpdateAsync(int panelId, PanelWriteRequest request)
    {
        var panel = await _db.Panels.FirstOrDefaultAsync(p => p.PanelId == panelId);
        if (panel == null)
            return (false, "Panel not found.");

        var name = request.PanelName.Trim();
        if (name.Length < 3)
            return (false, "Panel name is required.");
        panel.PanelName = name;
        panel.IsActive = request.IsActive;
        await _db.SaveChangesAsync();
        return (true, "Panel updated.");
    }

    public async Task<(bool Ok, string Message)> GrantAsync(PanelAccessRequest request)
    {
        if (request.RoleId == null && request.UserId == null)
            return (false, "Choose a role or a user.");
        if (!await _db.Panels.AnyAsync(p => p.PanelId == request.PanelId))
            return (false, "Panel not found.");

        var duplicate = await _db.PanelAccesses.AnyAsync(a =>
            a.PanelId == request.PanelId && a.RoleId == request.RoleId && a.UserId == request.UserId);
        if (duplicate)
            return (false, "That access already exists.");

        _db.PanelAccesses.Add(new PanelAccess
        {
            PanelId = request.PanelId,
            RoleId = request.RoleId,
            UserId = request.UserId
        });
        await _db.SaveChangesAsync();
        return (true, "Access granted.");
    }

    public async Task<(bool Ok, string Message)> RemoveAsync(int accessId, int adminUserId, string? otpCode)
    {
        if (!await _verification.VerifyOtpAsync(adminUserId, otpCode ?? ""))
            return (false, "Enter the OTP sent to your email before removing access.");

        var access = await _db.PanelAccesses.FirstOrDefaultAsync(a => a.AccessId == accessId);
        if (access == null)
            return (false, "Access record not found.");

        _db.PanelAccesses.Remove(access);
        await _db.SaveChangesAsync();
        return (true, "Access removed.");
    }
}
