using System.Globalization;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RestaurantManagement.Data;

namespace RestaurantManagement.Controllers;

[ApiController]
[Route("api/management/analytics")]
[Authorize(AuthenticationSchemes = KhayyamAdminSession.Scheme, Roles = "Admin")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ManagementAnalyticsController : ControllerBase
{
    private const string ExcelContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    private const string CurrencyFormat = "\"PKR \"#,##0.00";

    private readonly AppDbContext _db;

    public ManagementAnalyticsController(AppDbContext db)
    {
        _db = db;
    }

    [HttpGet]
    public async Task<IActionResult> Get(
        [FromQuery] int days = 30,
        [FromQuery] DateOnly? startDate = null,
        [FromQuery] DateOnly? endDate = null,
        CancellationToken cancellationToken = default)
    {
        var range = await ResolveRangeAsync(
            days, startDate, endDate, cancellationToken);

        if (range is null)
        {
            return BadRequest(new { message = RangeError(startDate, endDate) });
        }

        var report = await BuildReportAsync(range, cancellationToken);

        var ordersAwaitingConfirmation = await _db.CustomerOrders.AsNoTracking()
            .CountAsync(order => order.Status == "Pending", cancellationToken);

        var dispatchedDeliveries = await _db.Deliveries.AsNoTracking()
            .CountAsync(delivery => delivery.Status == "Dispatched", cancellationToken);

        var pendingWalletPayments = await _db.Payments.AsNoTracking()
            .CountAsync(payment => payment.Method == "Online Wallet"
                && payment.Status == "Pending"
                && payment.Order.Status != "Cancelled", cancellationToken);

        var unverifiedCustomers = await _db.Users.AsNoTracking()
            .CountAsync(user => user.Role.RoleName == "Customer"
                && !user.IsVerified, cancellationToken);

        return Ok(new
        {
            period = new
            {
                days = range.Days,
                from = DateOnly.FromDateTime(range.From),
                to = DateOnly.FromDateTime(range.Until.AddDays(-1))
            },
            totals = new
            {
                collectedRevenue = report.CollectedRevenue,
                previousRevenue = report.PreviousRevenue,
                ordersPlaced = report.OrdersPlaced,
                deliveredOrders = report.DeliveredOrders,
                paidOrders = report.PaidOrders,
                revenuePerPaidOrder = report.RevenuePerPaidOrder
            },
            revenueChart = BuildRevenueChart(range, report.DailyRevenue),
            orderStatuses = report.OrderStatuses.Select(row => new
            {
                status = row.Status,
                count = row.Count
            }),
            paymentMethods = report.PaymentMethods.Select(row => new
            {
                method = row.Method,
                amount = row.Amount
            }),
            topDishes = report.TopDishes.Select(row => new
            {
                itemName = row.ItemName,
                quantity = row.Quantity
            }),
            operations = new
            {
                ordersAwaitingConfirmation,
                dispatchedDeliveries,
                pendingWalletPayments,
                unverifiedCustomers
            }
        });
    }

    [HttpGet("export")]
    public async Task<IActionResult> Export(
        [FromQuery] int days = 30,
        [FromQuery] DateOnly? startDate = null,
        [FromQuery] DateOnly? endDate = null,
        CancellationToken cancellationToken = default)
    {
        var range = await ResolveRangeAsync(
            days, startDate, endDate, cancellationToken);

        if (range is null)
        {
            return BadRequest(new { message = RangeError(startDate, endDate) });
        }

        var report = await BuildReportAsync(range, cancellationToken);

        using var workbook = new XLWorkbook();

        WriteSummary(workbook, range, report);
        WriteDailyRevenue(workbook, report.DailyRevenue);
        await WriteOrdersAsync(workbook, range, cancellationToken);
        WriteTopDishes(workbook, report.TopDishes);

        cancellationToken.ThrowIfCancellationRequested();

        using var output = new MemoryStream();
        workbook.SaveAs(output);

        var fileName =
            $"Khayyam-Sales-{IsoDate(range.From)}-to-{IsoDate(range.Until.AddDays(-1))}.xlsx";

        return File(output.ToArray(), ExcelContentType, fileName);
    }

    private async Task<ReportRange?> ResolveRangeAsync(
        int days,
        DateOnly? startDate,
        DateOnly? endDate,
        CancellationToken cancellationToken)
    {
        if (startDate.HasValue || endDate.HasValue)
        {
            if (startDate is not DateOnly start
                || endDate is not DateOnly end
                || start > end
                || end == DateOnly.MaxValue)
            {
                return null;
            }

            // Midnight after the end date includes the entire selected end day.
            return new ReportRange(
                start.ToDateTime(TimeOnly.MinValue),
                end.AddDays(1).ToDateTime(TimeOnly.MinValue));
        }

        if (days is not (7 or 30 or 90))
        {
            return null;
        }

        var today = await _db.Database
            .SqlQueryRaw<DateTime>("SELECT CAST(SYSDATETIME() AS date) AS [Value]")
            .SingleAsync(cancellationToken);

        return new ReportRange(today.AddDays(1 - days), today.AddDays(1));
    }

    private async Task<SalesReport> BuildReportAsync(
        ReportRange range,
        CancellationToken cancellationToken)
    {
        var ordersInRange = _db.CustomerOrders.AsNoTracking()
            .Where(order => order.OrderDate >= range.From
                && order.OrderDate < range.Until);

        var orderStatuses = await ordersInRange
            .GroupBy(order => order.Status)
            .Select(group => new
            {
                Status = group.Key,
                Count = group.Count()
            })
            .OrderByDescending(row => row.Count)
            .ThenBy(row => row.Status)
            .ToListAsync(cancellationToken);

        var collectedPayments = _db.Payments.AsNoTracking()
            .Where(payment => payment.Status == "Paid"
                && (payment.Method == "Cash" || payment.Method == "Online Wallet"));

        var paymentsInRange = collectedPayments
            .Where(payment => payment.PaymentDate >= range.From
                && payment.PaymentDate < range.Until);

        var paymentGroups = await paymentsInRange
            .GroupBy(payment => new
            {
                Day = payment.PaymentDate.Date,
                payment.Method
            })
            .Select(group => new
            {
                group.Key.Day,
                group.Key.Method,
                Amount = group.Sum(payment => payment.Amount)
            })
            .ToListAsync(cancellationToken);

        var paidOrders = await paymentsInRange
            .Select(payment => payment.OrderId)
            .Distinct()
            .CountAsync(cancellationToken);

        decimal? previousRevenue = null;

        if ((range.From - DateTime.MinValue).Days >= range.Days)
        {
            var previousFrom = range.From.AddDays(-range.Days);

            previousRevenue = await collectedPayments
                .Where(payment => payment.PaymentDate >= previousFrom
                    && payment.PaymentDate < range.From)
                .SumAsync(payment => (decimal?)payment.Amount, cancellationToken) ?? 0m;
        }

        var dishes = await _db.OrderDetails.AsNoTracking()
            .Where(detail => detail.Order.OrderDate >= range.From
                && detail.Order.OrderDate < range.Until
                && detail.Order.Status != "Cancelled")
            .GroupBy(detail => new { detail.ItemId, detail.Item.ItemName })
            .Select(group => new
            {
                group.Key.ItemName,
                Quantity = group.Sum(detail => detail.Quantity)
            })
            .OrderByDescending(row => row.Quantity)
            .ThenBy(row => row.ItemName)
            .Take(5)
            .ToListAsync(cancellationToken);

        var revenue = paymentGroups.Sum(row => row.Amount);

        var dailyRevenue = paymentGroups
            .GroupBy(row => row.Day)
            .OrderBy(group => group.Key)
            .Select(group => new DailyAmount(group.Key, group.Sum(row => row.Amount)))
            .ToArray();

        var revenueByMethod = paymentGroups
            .GroupBy(row => row.Method)
            .Select(group => new MethodAmount(group.Key, group.Sum(row => row.Amount)))
            .OrderByDescending(row => row.Amount)
            .ToArray();

        return new SalesReport(
            revenue,
            previousRevenue,
            orderStatuses.Sum(row => row.Count),
            orderStatuses.Where(row => row.Status == "Delivered").Sum(row => row.Count),
            paidOrders,
            paidOrders == 0 ? 0m : decimal.Round(revenue / paidOrders, 2),
            dailyRevenue,
            orderStatuses.Select(row => new OrderStatusCount(row.Status, row.Count)).ToArray(),
            revenueByMethod,
            dishes.Select(row => new DishQuantity(row.ItemName, row.Quantity)).ToArray());
    }

    private static object[] BuildRevenueChart(
        ReportRange range,
        DailyAmount[] dailyRevenue)
    {
        var daysPerBar = (range.Days + 89) / 90;

        var totals = dailyRevenue
            .GroupBy(row => (row.Date - range.From).Days / daysPerBar)
            .ToDictionary(group => group.Key, group => group.Sum(row => row.Amount));

        var bars = new List<object>();

        for (var offset = 0; offset < range.Days; offset += daysPerBar)
        {
            var lastOffset = Math.Min(offset + daysPerBar, range.Days) - 1;

            bars.Add(new
            {
                from = DateOnly.FromDateTime(range.From.AddDays(offset)),
                to = DateOnly.FromDateTime(range.From.AddDays(lastOffset)),
                amount = totals.GetValueOrDefault(offset / daysPerBar)
            });
        }

        return bars.ToArray();
    }

    private static void WriteSummary(
        XLWorkbook workbook,
        ReportRange range,
        SalesReport report)
    {
        var sheet = workbook.Worksheets.Add("Summary");
        WriteHeader(sheet, "Metric", "Value");

        sheet.Cell(2, 1).Value = "Start date";
        sheet.Cell(2, 2).Value = IsoDate(range.From);

        sheet.Cell(3, 1).Value = "End date";
        sheet.Cell(3, 2).Value = IsoDate(range.Until.AddDays(-1));

        sheet.Cell(4, 1).Value = "Collected revenue (PKR)";
        sheet.Cell(4, 2).Value = report.CollectedRevenue;
        sheet.Cell(4, 2).Style.NumberFormat.Format = CurrencyFormat;

        sheet.Cell(5, 1).Value = "Orders placed";
        sheet.Cell(5, 2).Value = report.OrdersPlaced;

        sheet.Cell(6, 1).Value = "Delivered orders from this range";
        sheet.Cell(6, 2).Value = report.DeliveredOrders;

        sheet.Cell(7, 1).Value = "Orders with collected payments";
        sheet.Cell(7, 2).Value = report.PaidOrders;

        sheet.Cell(8, 1).Value = "Revenue per paid order (PKR)";
        sheet.Cell(8, 2).Value = report.RevenuePerPaidOrder;
        sheet.Cell(8, 2).Style.NumberFormat.Format = CurrencyFormat;

        sheet.Cell(10, 1).Value = "Payment method";
        sheet.Cell(10, 2).Value = "Collected revenue (PKR)";
        StyleHeader(sheet.Range(10, 1, 10, 2));

        var row = 11;

        foreach (var method in report.PaymentMethods)
        {
            sheet.Cell(row, 1).Value = method.Method == "Cash"
                ? "Cash on delivery"
                : "Wallet QR";

            sheet.Cell(row, 2).Value = method.Amount;
            sheet.Cell(row, 2).Style.NumberFormat.Format = CurrencyFormat;
            row++;
        }

        sheet.Cell(row + 1, 1).Value =
            "Revenue includes paid Cash and Wallet QR payments.";
        sheet.Cell(row + 2, 1).Value =
            "Daily Revenue shows dates with recorded paid cash or wallet payments.";

        sheet.Column(1).Width = 66;
        sheet.Column(2).Width = 28;
    }

    private static void WriteDailyRevenue(
        XLWorkbook workbook,
        DailyAmount[] dailyRevenue)
    {
        var sheet = workbook.Worksheets.Add("Daily Revenue");
        WriteHeader(sheet, "Payment date", "Collected revenue (PKR)");

        sheet.Column(1).Width = 18;
        sheet.Column(1).Style.DateFormat.Format = "yyyy-mm-dd";
        sheet.Column(2).Width = 28;
        sheet.Column(2).Style.NumberFormat.Format = CurrencyFormat;

        for (var index = 0; index < dailyRevenue.Length; index++)
        {
            sheet.Cell(index + 2, 1).Value = dailyRevenue[index].Date;
            sheet.Cell(index + 2, 2).Value = dailyRevenue[index].Amount;
        }
    }

    private async Task WriteOrdersAsync(
        XLWorkbook workbook,
        ReportRange range,
        CancellationToken cancellationToken)
    {
        const int maxWorksheetRows = 1_048_576;

        var sheetNumber = 1;
        var sheet = AddOrdersSheet(workbook, sheetNumber);
        var row = 2;

        var query = _db.CustomerOrders.AsNoTracking()
            .Where(order => order.OrderDate >= range.From
                && order.OrderDate < range.Until)
            .OrderByDescending(order => order.OrderDate)
            .ThenByDescending(order => order.OrderId)
            .Select(order => new
            {
                order.OrderId,
                order.OrderDate,
                order.OrderType,
                order.Status,
                order.TotalAmount
            });

        await foreach (var order in query.AsAsyncEnumerable().WithCancellation(cancellationToken))
        {
            if (row > maxWorksheetRows)
            {
                sheet = AddOrdersSheet(workbook, ++sheetNumber);
                row = 2;
            }

            sheet.Cell(row, 1).Value = FormatOrderNumber(order.OrderId);
            sheet.Cell(row, 2).Value = order.OrderDate;
            sheet.Cell(row, 3).Value = order.OrderType;
            sheet.Cell(row, 4).Value = order.Status;
            sheet.Cell(row, 5).Value = order.TotalAmount;
            row++;
        }
    }

    private static IXLWorksheet AddOrdersSheet(XLWorkbook workbook, int sheetNumber)
    {
        var name = sheetNumber == 1 ? "Orders" : $"Orders {sheetNumber}";
        var sheet = workbook.Worksheets.Add(name);

        WriteHeader(
            sheet,
            "Order number",
            "Placed at",
            "Order type",
            "Order status",
            "Order total (PKR)");

        sheet.Column(1).Width = 18;
        sheet.Column(2).Width = 23;
        sheet.Column(2).Style.DateFormat.Format = "yyyy-mm-dd hh:mm";
        sheet.Column(3).Width = 18;
        sheet.Column(4).Width = 18;
        sheet.Column(5).Width = 23;
        sheet.Column(5).Style.NumberFormat.Format = CurrencyFormat;

        return sheet;
    }

    private static void WriteTopDishes(XLWorkbook workbook, DishQuantity[] dishes)
    {
        var sheet = workbook.Worksheets.Add("Top Dishes");
        WriteHeader(sheet, "Rank", "Dish", "Quantity ordered");

        sheet.Column(1).Width = 10;
        sheet.Column(2).Width = 42;
        sheet.Column(3).Width = 22;

        for (var index = 0; index < dishes.Length; index++)
        {
            var row = index + 2;

            sheet.Cell(row, 1).Value = index + 1;
            sheet.Cell(row, 2).Value = dishes[index].ItemName;
            sheet.Cell(row, 3).Value = dishes[index].Quantity;
        }
    }

    private static void WriteHeader(IXLWorksheet sheet, params string[] labels)
    {
        for (var index = 0; index < labels.Length; index++)
        {
            sheet.Cell(1, index + 1).Value = labels[index];
        }

        StyleHeader(sheet.Range(1, 1, 1, labels.Length));
        sheet.SheetView.FreezeRows(1);
    }

    private static void StyleHeader(IXLRange range)
    {
        range.Style.Fill.BackgroundColor = XLColor.FromHtml("#6C1E36");
        range.Style.Font.FontColor = XLColor.White;
        range.Style.Font.Bold = true;
    }

    private static string FormatOrderNumber(int orderId) =>
        "KHY " + orderId.ToString(CultureInfo.InvariantCulture);

    private static string IsoDate(DateTime date) =>
        date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string RangeError(DateOnly? startDate, DateOnly? endDate) =>
        startDate.HasValue || endDate.HasValue
            ? "Choose both dates and make sure the end date is on or after the start date."
            : "Choose a 7-, 30-, or 90-day period.";

    private sealed record ReportRange(DateTime From, DateTime Until)
    {
        public int Days => (Until - From).Days;
    }

    private sealed record SalesReport(
        decimal CollectedRevenue,
        decimal? PreviousRevenue,
        int OrdersPlaced,
        int DeliveredOrders,
        int PaidOrders,
        decimal RevenuePerPaidOrder,
        DailyAmount[] DailyRevenue,
        OrderStatusCount[] OrderStatuses,
        MethodAmount[] PaymentMethods,
        DishQuantity[] TopDishes);

    private sealed record DailyAmount(DateTime Date, decimal Amount);
    private sealed record OrderStatusCount(string Status, int Count);
    private sealed record MethodAmount(string Method, decimal Amount);
    private sealed record DishQuantity(string ItemName, int Quantity);
}