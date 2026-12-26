using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using RestaurantManagement.Data;
using RestaurantManagement.DTOs;

namespace RestaurantManagement.Services;

public interface IDashboardService
{
    Task<object> GetSummary(DateTime from, DateTime to);
    Task<List<RevenueRow>> GetRevenueTrend(DateTime from, DateTime to);
    Task<List<TopItemRow>> GetTopItems(DateTime from, DateTime to);
    Task<List<CategorySalesRow>> GetSalesByCategory(DateTime from, DateTime to);
    Task<List<StatusCountRow>> GetOrderStatusCounts(DateTime from, DateTime to);
}

public class DashboardService : IDashboardService
{
    private readonly AppDbContext _db;
    private readonly ILogger<DashboardService> _logger;

    public DashboardService(AppDbContext db, ILogger<DashboardService> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task<object> GetSummary(DateTime from, DateTime to)
    {
        try
        {
            var rows = await QueryAsync<SummaryRow>("EXEC dbo.sp_GetSalesSummary @From, @To", from, to);
            return rows.FirstOrDefault() ?? new SummaryRow();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "sp_GetSalesSummary failed. Using a direct query.");
            return await SummaryFallback(from, to);
        }
    }

    public Task<List<RevenueRow>> GetRevenueTrend(DateTime from, DateTime to) =>
        QueryOrFallback(
            () => QueryAsync<RevenueRow>("EXEC dbo.sp_GetRevenueByDay @From, @To", from, to),
            () => RevenueFallback(from, to));

    public Task<List<TopItemRow>> GetTopItems(DateTime from, DateTime to) =>
        QueryOrFallback(
            () => QueryAsync<TopItemRow>("EXEC dbo.sp_GetTopItems @From, @To", from, to),
            () => TopItemsFallback(from, to));

    public Task<List<CategorySalesRow>> GetSalesByCategory(DateTime from, DateTime to) =>
        QueryOrFallback(
            () => QueryAsync<CategorySalesRow>("EXEC dbo.sp_GetSalesByCategory @From, @To", from, to),
            () => CategoryFallback(from, to));

    public Task<List<StatusCountRow>> GetOrderStatusCounts(DateTime from, DateTime to) =>
        QueryOrFallback(
            () => QueryAsync<StatusCountRow>("EXEC dbo.sp_GetOrderStatusCounts @From, @To", from, to),
            () => StatusFallback(from, to));

    private async Task<T> QueryOrFallback<T>(Func<Task<T>> query, Func<Task<T>> fallback)
    {
        try
        {
            return await query();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Dashboard stored procedure failed. Using a direct query.");
            return await fallback();
        }
    }

    private async Task<List<T>> QueryAsync<T>(string sql, DateTime from, DateTime to) where T : class
    {
        return await _db.Database.SqlQueryRaw<T>(
            sql,
            new SqlParameter("@From", from),
            new SqlParameter("@To", to)).ToListAsync();
    }

    private static DateTime Until(DateTime to) => to.Date.AddDays(1);
    private IQueryable<Models.CustomerOrder> Orders(DateTime from, DateTime to) =>
        _db.CustomerOrders.Where(o => o.OrderDate >= from && o.OrderDate < Until(to));

    private async Task<object> SummaryFallback(DateTime from, DateTime to)
    {
        var today = DateTime.Today;
        var tomorrow = today.AddDays(1);
        var paid = _db.Receipts.Include(r => r.Payment).Include(r => r.Order)
            .Where(r => r.Payment.Status == "Paid");
        return new SummaryRow
        {
            TodaySales = await paid.Where(r => r.Order.OrderDate >= today && r.Order.OrderDate < tomorrow).SumAsync(r => (decimal?)r.TotalAmount) ?? 0,
            TotalRevenue = await paid.Where(r => r.Order.OrderDate >= from && r.Order.OrderDate < Until(to)).SumAsync(r => (decimal?)r.TotalAmount) ?? 0,
            TotalOrders = await Orders(from, to).CountAsync(),
            PendingOrders = await Orders(from, to).CountAsync(o => o.Status == "Pending")
        };
    }

    private async Task<List<RevenueRow>> RevenueFallback(DateTime from, DateTime to)
    {
        var rows = await _db.Receipts.Include(r => r.Payment).Include(r => r.Order)
            .Where(r => r.Payment.Status == "Paid" && r.Order.OrderDate >= from && r.Order.OrderDate < Until(to))
            .GroupBy(r => r.Order.OrderDate.Date)
            .Select(g => new RevenueRow { SaleDate = g.Key, Revenue = g.Sum(x => x.TotalAmount) })
            .OrderBy(x => x.SaleDate)
            .ToListAsync();
        return rows;
    }

    private async Task<List<TopItemRow>> TopItemsFallback(DateTime from, DateTime to)
    {
        return await _db.OrderDetails
            .Where(d => d.Order.Status != "Cancelled" && d.Order.OrderDate >= from && d.Order.OrderDate < Until(to))
            .GroupBy(d => d.Item.ItemName)
            .Select(g => new TopItemRow
            {
                ItemName = g.Key,
                QtySold = g.Sum(x => x.Quantity),
                Revenue = g.Sum(x => x.Quantity * x.UnitPrice)
            })
            .OrderByDescending(x => x.QtySold)
            .Take(5)
            .ToListAsync();
    }

    private async Task<List<CategorySalesRow>> CategoryFallback(DateTime from, DateTime to)
    {
        return await _db.OrderDetails
            .Where(d => d.Order.Status != "Cancelled" && d.Order.OrderDate >= from && d.Order.OrderDate < Until(to))
            .GroupBy(d => d.Item.Category.CategoryName)
            .Select(g => new CategorySalesRow
            {
                CategoryName = g.Key,
                Revenue = g.Sum(x => x.Quantity * x.UnitPrice)
            })
            .OrderByDescending(x => x.Revenue)
            .ToListAsync();
    }

    private async Task<List<StatusCountRow>> StatusFallback(DateTime from, DateTime to)
    {
        return await Orders(from, to)
            .GroupBy(o => o.Status)
            .Select(g => new StatusCountRow { Status = g.Key, OrderCount = g.Count() })
            .ToListAsync();
    }
}
