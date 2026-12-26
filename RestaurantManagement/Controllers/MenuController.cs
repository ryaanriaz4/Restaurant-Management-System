using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RestaurantManagement.Data;

namespace RestaurantManagement.Controllers;

[ApiController]
[Route("api/menu")]
public class MenuController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken cancellationToken)
    {
        var items = await db.MenuItems
            .AsNoTracking()
            .Where(item => item.IsAvailable)
            .OrderBy(item => item.CategoryId)
            .ThenBy(item => item.ItemName)
            .Select(item => new
            {
                item.ItemId,
                item.ItemName,
                item.Price,
                item.ImageUrl,
                Category = item.Category.CategoryName
            })
            .ToListAsync(cancellationToken);

        return Ok(items);
    }
}