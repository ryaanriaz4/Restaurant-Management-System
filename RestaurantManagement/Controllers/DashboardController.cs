using Microsoft.AspNetCore.Mvc;
using RestaurantManagement.Data;
using RestaurantManagement.Services;

namespace RestaurantManagement.Controllers;

[ApiController]
[Route("api/dashboard")]
public class DashboardController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IDashboardService _dashboard;

    public DashboardController(AppDbContext db, IDashboardService dashboard)
    {
        _db = db;
        _dashboard = dashboard;
    }

    [HttpGet("summary")]
    public Task<IActionResult> Summary([FromQuery] DateTime? from, [FromQuery] DateTime? to) =>
        Guard(() => _dashboard.GetSummary(Start(from), End(to)));

    [HttpGet("revenue")]
    public Task<IActionResult> Revenue([FromQuery] DateTime? from, [FromQuery] DateTime? to) =>
        Guard(() => _dashboard.GetRevenueTrend(Start(from), End(to)));

    [HttpGet("top-items")]
    public Task<IActionResult> TopItems([FromQuery] DateTime? from, [FromQuery] DateTime? to) =>
        Guard(() => _dashboard.GetTopItems(Start(from), End(to)));

    [HttpGet("sales-by-category")]
    public Task<IActionResult> ByCategory([FromQuery] DateTime? from, [FromQuery] DateTime? to) =>
        Guard(() => _dashboard.GetSalesByCategory(Start(from), End(to)));

    [HttpGet("order-status")]
    public Task<IActionResult> OrderStatus([FromQuery] DateTime? from, [FromQuery] DateTime? to) =>
        Guard(() => _dashboard.GetOrderStatusCounts(Start(from), End(to)));

    private async Task<IActionResult> Guard<T>(Func<Task<T>> action)
    {
        var (user, error) = await UserContext.RequireAsync(Request, _db);
        if (error != null) return error;
        if (!await UserContext.CanOpenAdminAsync(_db, user!))
            return StatusCode(403, new { success = false, message = "Your role does not have dashboard access." });
        return Ok(await action());
    }

    private static DateTime Start(DateTime? from) => (from ?? DateTime.Today.AddDays(-29)).Date;
    private static DateTime End(DateTime? to) => (to ?? DateTime.Today).Date;
}
