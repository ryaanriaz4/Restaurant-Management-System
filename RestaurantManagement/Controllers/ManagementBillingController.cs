using System.Globalization;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RestaurantManagement.Data;
using RestaurantManagement.Models;

namespace RestaurantManagement.Controllers;

[ApiController]
[Route("api/management/billing")]
[Authorize(AuthenticationSchemes = KhayyamAdminSession.Scheme, Roles = "Admin")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ManagementBillingController : ControllerBase
{
    private const int PageSize = 25;
    private const string ExcelContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    private readonly AppDbContext _db;

    public ManagementBillingController(AppDbContext db)
    {
        _db = db;
    }

    [HttpGet("receipts")]
    public async Task<IActionResult> GetReceipts(
        [FromQuery] string? search,
        [FromQuery] int? beforeId,
        CancellationToken cancellationToken)
    {
        var term = search?.Trim();

        if (term is { Length: > 100 } || beforeId is <= 0)
        {
            return BadRequest(new { message = "Invalid receipt search." });
        }

        var query = _db.CustomerOrders.AsNoTracking();

        if (!string.IsNullOrEmpty(term))
        {
            if (int.TryParse(term, out var orderId) && orderId > 0)
            {
                query = query.Where(order =>
                    order.OrderId == orderId || order.OrderNo == term);
            }
            else
            {
                var reference = term.ToUpperInvariant();

                query = query.Where(order =>
                    order.OrderNo.Contains(reference)
                    || order.Customer.User.FullName.Contains(term));
            }
        }

        if (beforeId is int cursor)
        {
            query = query.Where(order => order.OrderId < cursor);
        }

        var records = await query
            .OrderByDescending(order => order.OrderId)
            .Take(PageSize + 1)
            .Select(order => new
            {
                orderId = order.OrderId,
                orderNo = order.OrderNo,
                orderDate = order.OrderDate,
                customerName = order.Customer.User.FullName,
                orderStatus = order.Status,
                totalAmount = order.TotalAmount,
                paymentStatus = order.Payments
                    .OrderByDescending(payment => payment.PaymentId)
                    .Select(payment => payment.Status)
                    .FirstOrDefault()
            })
            .ToListAsync(cancellationToken);

        int? nextBeforeId = null;

        if (records.Count > PageSize)
        {
            records.RemoveAt(PageSize);
            nextBeforeId = records[^1].orderId;
        }

        return Ok(new { records, nextBeforeId });
    }

    [HttpGet("receipt")]
    public async Task<IActionResult> GetReceipt(
        [FromQuery] int? orderId,
        [FromQuery] string? orderNo,
        CancellationToken cancellationToken)
    {
        var reference = orderNo?.Trim().ToUpperInvariant();

        if (orderId is <= 0
            || reference is { Length: > 30 }
            || (orderId is null && string.IsNullOrEmpty(reference)))
        {
            return BadRequest(new { message = "Enter a valid order ID or order number." });
        }

        var query = _db.CustomerOrders.AsNoTracking();

        if (orderId is int id)
        {
            query = query.Where(order => order.OrderId == id);
        }
        else if (int.TryParse(reference, out var numericId) && numericId > 0)
        {
            query = query.Where(order => order.OrderId == numericId);
        }
        else
        {
            query = query.Where(order => order.OrderNo == reference);
        }

        var receipt = await SelectReceiptDetails(query)
            .SingleOrDefaultAsync(cancellationToken);

        if (receipt is null)
        {
            return NotFound(new { message = "No order matches that reference." });
        }

        return Ok(receipt);
    }

    [HttpGet("export")]
    public async Task<IActionResult> ExportReceipts(CancellationToken cancellationToken)
    {
        using var workbook = new XLWorkbook();

        var receipts = new ExportSheet(
            workbook,
            "Receipts",
            new[]
            {
                "Order ID", "Order number", "Placed", "Customer", "Order status",
                "Latest payment status", "Order total (PKR)"
            },
            dateColumn: 3,
            moneyColumns: new[] { 7 });

        var items = new ExportSheet(
            workbook,
            "Items",
            new[]
            {
                "Order ID", "Order number", "Dish", "Quantity",
                "Unit price (PKR)", "Line total (PKR)"
            },
            moneyColumns: new[] { 5, 6 });

        var payments = new ExportSheet(
            workbook,
            "Payments",
            new[] { "Order ID", "Order number", "Method", "Amount (PKR)", "Status" },
            moneyColumns: new[] { 4 });

        var orders = _db.CustomerOrders.AsNoTracking()
            .OrderByDescending(order => order.OrderId);

        await foreach (var receipt in SelectReceiptDetails(orders)
            .AsAsyncEnumerable()
            .WithCancellation(cancellationToken))
        {
            var orderNumber = FormatOrderNumber(receipt.orderId);

            receipts.Add(
                receipt.orderId,
                orderNumber,
                receipt.orderDate,
                receipt.customerName,
                receipt.orderStatus,
                receipt.payments.FirstOrDefault()?.status ?? "No payment recorded",
                receipt.totalAmount);

            foreach (var dish in receipt.dishes)
            {
                items.Add(
                    receipt.orderId,
                    orderNumber,
                    dish.itemName,
                    dish.quantity,
                    dish.unitPrice,
                    dish.lineTotal);
            }

            foreach (var payment in receipt.payments)
            {
                var method = payment.method switch
                {
                    "Cash" => "Cash on delivery",
                    "Online Wallet" => "Wallet QR",
                    _ => payment.method
                };

                payments.Add(
                    receipt.orderId,
                    orderNumber,
                    method,
                    payment.amount,
                    payment.status);
            }
        }

        cancellationToken.ThrowIfCancellationRequested();

        using var output = new MemoryStream();
        workbook.SaveAs(output);

        return File(output.ToArray(), ExcelContentType, "Khayyam-Receipts.xlsx");
    }

    private static string FormatOrderNumber(int orderId) =>
        "KHY " + orderId.ToString(CultureInfo.InvariantCulture);

    private static IQueryable<ReceiptDetails> SelectReceiptDetails(
        IQueryable<CustomerOrder> orders)
    {
        return orders.AsSplitQuery()
            .Select(order => new ReceiptDetails
            {
                orderId = order.OrderId,
                orderNo = order.OrderNo,
                orderDate = order.OrderDate,
                customerName = order.Customer.User.FullName,
                orderStatus = order.Status,
                totalAmount = order.TotalAmount,
                dishes = order.OrderDetails
                    .OrderBy(detail => detail.DetailId)
                    .Select(detail => new ReceiptItem
                    {
                        itemName = detail.Item.ItemName,
                        quantity = detail.Quantity,
                        unitPrice = detail.UnitPrice,
                        lineTotal = detail.UnitPrice * detail.Quantity
                    })
                    .ToList(),
                payments = order.Payments
                    .OrderByDescending(payment => payment.PaymentId)
                    .Select(payment => new ReceiptPayment
                    {
                        method = payment.Method,
                        amount = payment.Amount,
                        status = payment.Status
                    })
                    .ToList()
            });
    }

    private sealed class ReceiptDetails
    {
        public int orderId { get; init; }
        public string orderNo { get; init; } = "";
        public DateTime orderDate { get; init; }
        public string customerName { get; init; } = "";
        public string orderStatus { get; init; } = "";
        public decimal totalAmount { get; init; }
        public List<ReceiptItem> dishes { get; init; } = new();
        public List<ReceiptPayment> payments { get; init; } = new();
    }

    private sealed class ReceiptItem
    {
        public string itemName { get; init; } = "";
        public int quantity { get; init; }
        public decimal unitPrice { get; init; }
        public decimal lineTotal { get; init; }
    }

    private sealed class ReceiptPayment
    {
        public string method { get; init; } = "";
        public decimal amount { get; init; }
        public string status { get; init; } = "";
    }

    private sealed class ExportSheet
    {
        private const int MaxRows = 1_048_576;
        private const string CurrencyFormat = "\"PKR \"#,##0.00";

        private readonly XLWorkbook _workbook;
        private readonly string _name;
        private readonly string[] _headers;
        private readonly int _dateColumn;
        private readonly int[] _moneyColumns;

        private IXLWorksheet _sheet;
        private int _sheetNumber;
        private int _nextRow;

        public ExportSheet(
            XLWorkbook workbook,
            string name,
            string[] headers,
            int dateColumn = 0,
            int[]? moneyColumns = null)
        {
            _workbook = workbook;
            _name = name;
            _headers = headers;
            _dateColumn = dateColumn;
            _moneyColumns = moneyColumns ?? Array.Empty<int>();
            _sheet = CreateSheet();
        }

        public void Add(params XLCellValue[] values)
        {
            if (_nextRow > MaxRows)
            {
                _sheet = CreateSheet();
            }

            for (var index = 0; index < values.Length; index++)
            {
                _sheet.Cell(_nextRow, index + 1).Value = values[index];
            }

            _nextRow++;
        }

        private IXLWorksheet CreateSheet()
        {
            _sheetNumber++;
            _nextRow = 2;

            var name = _sheetNumber == 1 ? _name : $"{_name} {_sheetNumber}";
            var sheet = _workbook.Worksheets.Add(name);

            for (var index = 0; index < _headers.Length; index++)
            {
                var column = index + 1;
                sheet.Cell(1, column).Value = _headers[index];
                sheet.Column(column).Width = _headers[index] switch
                {
                    "Order ID" => 12,
                    "Order number" => 18,
                    "Customer" or "Dish" => 34,
                    _ => 24
                };
            }

            var heading = sheet.Range(1, 1, 1, _headers.Length);
            heading.Style.Fill.BackgroundColor = XLColor.FromHtml("#681D38");
            heading.Style.Font.FontColor = XLColor.White;
            heading.Style.Font.Bold = true;
            sheet.SheetView.FreezeRows(1);

            if (_dateColumn > 0)
            {
                sheet.Column(_dateColumn).Style.DateFormat.Format = "yyyy-mm-dd hh:mm";
            }

            foreach (var column in _moneyColumns)
            {
                sheet.Column(column).Style.NumberFormat.Format = CurrencyFormat;
            }

            return sheet;
        }
    }
}