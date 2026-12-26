using System.Data;
using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using RestaurantManagement.Data;

namespace RestaurantManagement.Controllers;

[ApiController]
[Route("api/management/payments")]
[Authorize(AuthenticationSchemes = KhayyamAdminSession.Scheme)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ManagementPaymentsController : ControllerBase
{
    private const int PageSize = 25;
    private readonly AppDbContext _db;

    public ManagementPaymentsController(AppDbContext db)
    {
        _db = db;
    }

    private async Task<bool> IsAdminAsync(CancellationToken cancellationToken)
    {
        var claim = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (!int.TryParse(claim, out var userId) || userId <= 0)
        {
            return false;
        }

        return await _db.Users.AsNoTracking().AnyAsync(
            user => user.UserId == userId
                && user.IsVerified
                && user.Role.RoleName == "Admin",
            cancellationToken);
    }

    [HttpGet]
    public async Task<IActionResult> Get(
        [FromQuery] string status = "Pending",
        [FromQuery] int? beforeId = null,
        CancellationToken cancellationToken = default)
    {
        if (!await IsAdminAsync(cancellationToken))
        {
            return StatusCode(403, new { message = "A verified admin account is required." });
        }

        if (status is not ("Pending" or "Paid") || beforeId is <= 0)
        {
            return BadRequest(new { message = "Invalid payment filter." });
        }

        await using var connection = new SqlConnection(_db.Database.GetConnectionString());
        await connection.OpenAsync(cancellationToken);

        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT TOP (@FetchCount)
                p.PaymentId,
                p.OrderId,
                o.OrderNo,
                p.Amount,
                p.Status,
                NULLIF(LTRIM(RTRIM(c.WalletReference)), N'') AS WalletReference
            FROM dbo.Payment AS p
            INNER JOIN dbo.CustomerOrder AS o ON o.OrderId = p.OrderId
            LEFT JOIN dbo.CheckoutOrder AS c ON c.OrderId = p.OrderId
            WHERE p.Method = N'Online Wallet'
              AND p.Status = @Status
              AND (@BeforeId IS NULL OR p.PaymentId < @BeforeId)
            ORDER BY p.PaymentId DESC;
            """;

        command.Parameters.Add("@FetchCount", SqlDbType.Int).Value = PageSize + 1;
        command.Parameters.Add("@Status", SqlDbType.NVarChar, 20).Value = status;
        command.Parameters.Add("@BeforeId", SqlDbType.Int).Value =
            beforeId.HasValue ? (object)beforeId.Value : DBNull.Value;

        var payments = new List<WalletPayment>();

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        while (await reader.ReadAsync(cancellationToken))
        {
            var orderId = reader.GetInt32(1);

            payments.Add(new WalletPayment(
                reader.GetInt32(0),
                orderId,
                reader.GetString(2),
                "KHY " + orderId.ToString(CultureInfo.InvariantCulture),
                reader.GetDecimal(3),
                reader.GetString(4),
                reader.IsDBNull(5) ? null : reader.GetString(5)));
        }

        int? nextBeforeId = null;

        if (payments.Count > PageSize)
        {
            payments.RemoveAt(PageSize);
            nextBeforeId = payments[^1].PaymentId;
        }

        return Ok(new { payments, nextBeforeId });
    }

    [HttpPost("{paymentId:int}/mark-paid")]
    public async Task<IActionResult> MarkPaid(
        int paymentId,
        MarkPaidRequest request,
        CancellationToken cancellationToken)
    {
        if (!await IsAdminAsync(cancellationToken))
        {
            return StatusCode(403, new { message = "A verified admin account is required." });
        }

        if (!string.Equals(
                Request.Headers["X-Khayyam-Client"].ToString(),
                "web",
                StringComparison.Ordinal))
        {
            return BadRequest(new { message = "Invalid payment request." });
        }

        var reference = request.WalletReference?.Trim();

        if (paymentId <= 0 || string.IsNullOrEmpty(reference)
            || reference.Length > 100 || request.Amount <= 0
            || request.Amount > 99_999_999.99m
            || decimal.Round(request.Amount, 2) != request.Amount)
        {
            return BadRequest(new { message = "A valid wallet reference and amount are required." });
        }

        await using var connection = new SqlConnection(_db.Database.GetConnectionString());
        await connection.OpenAsync(cancellationToken);

        await using var command = connection.CreateCommand();
        command.CommandText = """
            SET NOCOUNT ON;

            DECLARE @UpdatedPayments TABLE (PaymentId INT NOT NULL);

            UPDATE p
            SET p.Status = N'Paid',
                p.PaymentDate = SYSDATETIME()
            OUTPUT inserted.PaymentId INTO @UpdatedPayments (PaymentId)
            FROM dbo.Payment AS p
            INNER JOIN dbo.CheckoutOrder AS c WITH (UPDLOCK, HOLDLOCK)
                ON c.OrderId = p.OrderId
            WHERE p.PaymentId = @PaymentId
              AND p.Method = N'Online Wallet'
              AND p.Status = N'Pending'
              AND p.Amount = @Amount
              AND LTRIM(RTRIM(c.WalletReference)) = @Reference
              AND NOT EXISTS (
                  SELECT 1
                  FROM dbo.Payment AS verified WITH (UPDLOCK, HOLDLOCK)
                  INNER JOIN dbo.CheckoutOrder AS usedReference WITH (HOLDLOCK)
                      ON usedReference.OrderId = verified.OrderId
                  WHERE verified.PaymentId <> @PaymentId
                    AND verified.Method = N'Online Wallet'
                    AND verified.Status IN (N'Paid', N'Refunded')
                    AND LTRIM(RTRIM(usedReference.WalletReference)) = @Reference
              );

            SELECT PaymentId FROM @UpdatedPayments;
            """;

        command.Parameters.Add("@PaymentId", SqlDbType.Int).Value = paymentId;
        command.Parameters.Add("@Reference", SqlDbType.NVarChar, 100).Value = reference;

        var amount = command.Parameters.Add("@Amount", SqlDbType.Decimal);
        amount.Precision = 10;
        amount.Scale = 2;
        amount.Value = request.Amount;

        try
        {
            var updatedPaymentId = await command.ExecuteScalarAsync(cancellationToken);

            if (updatedPaymentId is int)
            {
                return Ok(new { message = "Wallet payment marked as paid." });
            }
        }
        catch (SqlException exception) when (exception.Number == 1205)
        {
            return Conflict(new
            {
                message = "Another payment update ran at the same time. Refresh and check the payment again."
            });
        }

        return Conflict(new
        {
            message = "The payment changed or this reference was already used. Refresh and check the transfer again."
        });
    }

    public sealed record WalletPayment(
        int PaymentId,
        int OrderId,
        string OrderNo,
        string DisplayOrderNumber,
        decimal Amount,
        string Status,
        string? WalletReference);

    public sealed record MarkPaidRequest(string? WalletReference, decimal Amount);
}