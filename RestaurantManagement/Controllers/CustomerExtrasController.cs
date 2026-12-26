using Microsoft.AspNetCore.Mvc;
using RestaurantManagement.Data;
using RestaurantManagement.DTOs;
using RestaurantManagement.Services;

namespace RestaurantManagement.Controllers;

[ApiController]
[Route("api")]
public class CustomerExtrasController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IContactService _contact;

    public CustomerExtrasController(AppDbContext db, IContactService contact)
    {
        _db = db;
        _contact = contact;
    }

    [HttpPost("customers/onboarding")]
    public async Task<IActionResult> Onboarding(OnboardingRequest request)
    {
        var (user, error) = await UserContext.RequireAsync(Request, _db);
        if (error != null) return error;
        if (user!.Customer == null)
            return BadRequest(new { success = false, message = "This account has no customer profile." });

        var phone = request.Phone.Trim();
        var address = request.Address.Trim();
        if (phone.Length < 7 || address.Length < 5)
            return BadRequest(new { success = false, message = "Enter a phone number and a delivery address." });

        user.Customer.Phone = phone.Length > 20 ? phone[..20] : phone;
        user.Customer.DefaultAddress = address.Length > 250 ? address[..250] : address;
        user.Customer.OnboardingDone = true;
        await _db.SaveChangesAsync();
        return Ok(new { success = true, message = "Profile saved.", phone = user.Customer.Phone, address = user.Customer.DefaultAddress });
    }

    [HttpGet("customers/me")]
    public async Task<IActionResult> Me()
    {
        var (user, error) = await UserContext.RequireAsync(Request, _db);
        if (error != null) return error;
        return Ok(new
        {
            user!.UserId,
            user.FullName,
            user.Email,
            role = user.Role.RoleName,
            phone = user.Customer?.Phone,
            address = user.Customer?.DefaultAddress,
            onboardingDone = user.Customer?.OnboardingDone ?? true
        });
    }

    [HttpPost("contact")]
    public async Task<IActionResult> Send(ContactRequest request)
    {
        var (user, error) = await UserContext.RequireAsync(Request, _db);
        if (error != null) return error;
        var result = await _contact.SendAsync(user!, request);
        return result.Ok ? Ok(new { success = true, message = result.Message }) : BadRequest(new { success = false, message = result.Message });
    }

    [HttpGet("contact")]
    public async Task<IActionResult> Inbox()
    {
        var (user, error) = await UserContext.RequireAsync(Request, _db);
        if (error != null) return error;
        if (!await UserContext.CanOpenAdminAsync(_db, user!))
            return StatusCode(403, new { success = false, message = "Only staff can read messages." });
        return Ok(await _contact.ListAsync());
    }
}
