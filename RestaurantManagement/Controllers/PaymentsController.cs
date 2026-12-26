using Microsoft.AspNetCore.Mvc;
using RestaurantManagement.Data;
using RestaurantManagement.DTOs;
using RestaurantManagement.Services;

namespace RestaurantManagement.Controllers;

[ApiController]
[Route("api/payments")]
public class PaymentsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IPaymentService _payments;

    public PaymentsController(AppDbContext db, IPaymentService payments)
    {
        _db = db;
        _payments = payments;
    }

    [HttpPost]
    public async Task<IActionResult> Pay(PaymentRequest request)
    {
        var (user, error) = await UserContext.RequireAsync(Request, _db);
        if (error != null) return error;
        var result = await _payments.PayAsync(user!, request);
        return result.Ok
            ? Ok(new { success = true, message = result.Message, receipt = result.Data })
            : BadRequest(new { success = false, message = result.Message });
    }
}
