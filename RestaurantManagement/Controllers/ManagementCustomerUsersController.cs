using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RestaurantManagement.Data;

namespace RestaurantManagement.Controllers;

[ApiController]
[Route("api/management/customer-users")]
[Authorize(AuthenticationSchemes = KhayyamAdminSession.Scheme, Roles = "Admin")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ManagementCustomerUsersController : ControllerBase
{
    private const int PageSize = 25;
    private readonly AppDbContext _db;

    public ManagementCustomerUsersController(AppDbContext db)
    {
        _db = db;
    }

    [HttpGet]
    public async Task<IActionResult> Get(
        [FromQuery] string? search = null,
        [FromQuery] string verification = "all",
        [FromQuery] int? beforeId = null,
        CancellationToken cancellationToken = default)
    {
        var term = search?.Trim() ?? string.Empty;

        if (term.Length > 150
            || verification is not ("all" or "verified" or "unverified")
            || beforeId is <= 0)
        {
            return BadRequest(new { message = "Invalid customer search or filter." });
        }

        var query = _db.Users
            .AsNoTracking()
            .Where(user => user.Role.RoleName == "Customer");

        if (verification != "all")
        {
            var isVerified = verification == "verified";
            query = query.Where(user => user.IsVerified == isVerified);
        }

        if (term.Length > 0)
        {
            query = query.Where(user =>
                user.FullName.Contains(term)
                || user.Email.Contains(term)
                || (user.Customer != null
                    && user.Customer.Phone != null
                    && user.Customer.Phone.Contains(term)));
        }

        if (beforeId is int cursor)
        {
            query = query.Where(user => user.UserId < cursor);
        }

        var customers = await query
            .OrderByDescending(user => user.UserId)
            .Take(PageSize + 1)
            .Select(user => new
            {
                userId = user.UserId,
                fullName = user.FullName,
                email = user.Email,
                phone = user.Customer == null ? null : user.Customer.Phone,
                isVerified = user.IsVerified
            })
            .ToListAsync(cancellationToken);

        int? nextBeforeId = null;

        if (customers.Count > PageSize)
        {
            customers.RemoveAt(PageSize);
            nextBeforeId = customers[^1].userId;
        }

        return Ok(new { customers, nextBeforeId });
    }
}