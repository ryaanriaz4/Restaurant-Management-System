using Microsoft.AspNetCore.Mvc;
using RestaurantManagement.Data;
using RestaurantManagement.Services;

namespace RestaurantManagement.Controllers;

[ApiController]
[Route("api/receipts")]
public class ReceiptsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IReceiptService _receipts;

    public ReceiptsController(AppDbContext db, IReceiptService receipts)
    {
        _db = db;
        _receipts = receipts;
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Get(int id)
    {
        var (user, error) = await UserContext.RequireAsync(Request, _db);
        if (error != null) return error;
        var result = await _receipts.GetAsync(user!, id);
        return result.Ok ? Ok(result.Data) : BadRequest(new { success = false, message = result.Message });
    }
}
