using Microsoft.AspNetCore.Mvc;
using RestaurantManagement.Data;
using RestaurantManagement.DTOs;
using RestaurantManagement.Services;

namespace RestaurantManagement.Controllers;

[ApiController]
[Route("api/users")]
public class UsersController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IUserAdminService _users;

    public UsersController(AppDbContext db, IUserAdminService users)
    {
        _db = db;
        _users = users;
    }

    [HttpGet]
    public async Task<IActionResult> List([FromQuery] string? search)
    {
        var (_, error) = await RequireAdmin();
        if (error != null) return error;
        return Ok(await _users.ListAsync(search));
    }

    [HttpGet("roles")]
    public async Task<IActionResult> Roles()
    {
        var (_, error) = await RequireAdmin();
        if (error != null) return error;
        return Ok(await _users.RolesAsync());
    }

    [HttpPost]
    public async Task<IActionResult> Create(CreateUserRequest request)
    {
        var (_, error) = await RequireAdmin();
        if (error != null) return error;
        var result = await _users.CreateAsync(request);
        return result.Ok ? Ok(new { success = true, message = result.Message }) : BadRequest(new { success = false, message = result.Message });
    }

    [HttpPut("{id:int}/role")]
    public async Task<IActionResult> ChangeRole(int id, ChangeRoleRequest request)
    {
        var (user, error) = await RequireAdmin();
        if (error != null) return error;
        var result = await _users.ChangeRoleAsync(id, user!.UserId, request);
        return result.Ok ? Ok(new { success = true, message = result.Message }) : BadRequest(new { success = false, message = result.Message });
    }

    private async Task<(Models.User? User, IActionResult? Error)> RequireAdmin()
    {
        var (user, error) = await UserContext.RequireAsync(Request, _db);
        if (error != null) return (null, error);
        if (!UserContext.IsAdmin(user!))
            return (null, StatusCode(403, new { success = false, message = "Only an administrator can manage users." }));
        return (user, null);
    }
}
