using Microsoft.AspNetCore.Mvc;
using RestaurantManagement.Data;
using RestaurantManagement.DTOs;
using RestaurantManagement.Services;

namespace RestaurantManagement.Controllers;

[ApiController]
[Route("api/panels")]
public class PanelsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IPanelAdminService _panels;

    public PanelsController(AppDbContext db, IPanelAdminService panels)
    {
        _db = db;
        _panels = panels;
    }

    [HttpGet]
    public async Task<IActionResult> List()
    {
        var (user, error) = await RequireAdmin();
        if (error != null) return error;
        return Ok(await _panels.ListAsync());
    }

    [HttpPost]
    public async Task<IActionResult> Create(PanelWriteRequest request)
    {
        var (_, error) = await RequireAdmin();
        if (error != null) return error;
        var result = await _panels.CreateAsync(request);
        return result.Ok ? Ok(new { success = true, message = result.Message }) : BadRequest(new { success = false, message = result.Message });
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, PanelWriteRequest request)
    {
        var (_, error) = await RequireAdmin();
        if (error != null) return error;
        var result = await _panels.UpdateAsync(id, request);
        return result.Ok ? Ok(new { success = true, message = result.Message }) : BadRequest(new { success = false, message = result.Message });
    }

    [HttpPost("access")]
    public async Task<IActionResult> Grant(PanelAccessRequest request)
    {
        var (_, error) = await RequireAdmin();
        if (error != null) return error;
        var result = await _panels.GrantAsync(request);
        return result.Ok ? Ok(new { success = true, message = result.Message }) : BadRequest(new { success = false, message = result.Message });
    }

    [HttpPost("access/{id:int}/remove")]
    public async Task<IActionResult> Remove(int id, OtpRequest request)
    {
        var (user, error) = await RequireAdmin();
        if (error != null) return error;
        var result = await _panels.RemoveAsync(id, user!.UserId, request.OtpCode);
        return result.Ok ? Ok(new { success = true, message = result.Message }) : BadRequest(new { success = false, message = result.Message });
    }

    private async Task<(Models.User? User, IActionResult? Error)> RequireAdmin()
    {
        var (user, error) = await UserContext.RequireAsync(Request, _db);
        if (error != null) return (null, error);
        if (!UserContext.IsAdmin(user!))
            return (null, StatusCode(403, new { success = false, message = "Only an administrator can manage panels." }));
        return (user, null);
    }
}
