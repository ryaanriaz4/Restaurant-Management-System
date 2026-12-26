using Microsoft.AspNetCore.Mvc;
using RestaurantManagement.Data;
using RestaurantManagement.DTOs;
using RestaurantManagement.Services;

namespace RestaurantManagement.Controllers;

[ApiController]
[Route("api/deliveries")]
public class DeliveriesController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IDeliveryService _deliveries;

    public DeliveriesController(AppDbContext db, IDeliveryService deliveries)
    {
        _db = db;
        _deliveries = deliveries;
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Get(int id)
    {
        var (user, error) = await UserContext.RequireAsync(Request, _db);
        if (error != null) return error;
        if (user!.Role.RoleName != "Customer" && !await UserContext.CanOpenAdminAsync(_db, user))
            return StatusCode(403, new { success = false, message = "You cannot view this delivery." });

        var delivery = await _deliveries.GetAsync(id);
        return delivery == null ? NotFound(new { success = false, message = "Delivery not found." }) : Ok(delivery);
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, StatusRequest request)
    {
        var (user, error) = await UserContext.RequireAsync(Request, _db);
        if (error != null) return error;
        if (!await UserContext.CanOpenAdminAsync(_db, user!))
            return StatusCode(403, new { success = false, message = "Only staff with panel access can update a delivery." });
        var result = await _deliveries.UpdateStatusAsync(id, request.Status);
        return result.Ok ? Ok(new { success = true, message = result.Message }) : BadRequest(new { success = false, message = result.Message });
    }
}
