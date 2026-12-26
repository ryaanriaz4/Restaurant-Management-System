using System.Data;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace RestaurantManagement.Controllers;

[ApiController]
[Route("api/checkout")]
[Authorize(AuthenticationSchemes = "Khayyam.Customer")]
public sealed class CheckoutController(IConfiguration configuration) : ControllerBase
{
    public sealed record CheckoutLine(int ItemId, int Quantity);

    public sealed record QuoteRequest(
        string? DeliveryType,
        CheckoutLine?[]? Lines);

    public sealed record OrderRequest(
        Guid Key,
        string? Address,
        string? DeliveryType,
        string? PaymentMethod,
        CheckoutLine?[]? Lines);

    public sealed record WalletReferenceRequest(string? Reference);

    [HttpPost("quote")]
    [Consumes("application/json")]
    public Task<IActionResult> Quote(QuoteRequest request, CancellationToken cancellationToken)
    {
        return ReadCheckout(
            request.DeliveryType,
            request.Lines,
            null,
            null,
            null,
            cancellationToken);
    }

    [HttpPost("orders")]
    [Consumes("application/json")]
    public Task<IActionResult> CreateOrder(
        OrderRequest request,
        CancellationToken cancellationToken)
    {
        var address = request.Address?.Trim() ?? "";

        if (request.Key == Guid.Empty)
            return Task.FromResult<IActionResult>(BadRequest(new
            {
                message = "The checkout request key is missing."
            }));

        if (address.Length is < 1 or > 250)
            return Task.FromResult<IActionResult>(BadRequest(new
            {
                message = "Enter a delivery address of 1 to 250 characters."
            }));

        if (request.PaymentMethod is not ("Cash" or "Card" or "Online Wallet"))
            return Task.FromResult<IActionResult>(BadRequest(new
            {
                message = "Choose cash, card, or online wallet."
            }));

        return ReadCheckout(
            request.DeliveryType,
            request.Lines,
            request.Key,
            address,
            request.PaymentMethod,
            cancellationToken);
    }

    [HttpPost("orders/{orderId:int}/wallet-reference")]
    [Consumes("application/json")]
    public async Task<IActionResult> SaveWalletReference(
        int orderId,
        WalletReferenceRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        var reference = request.Reference?.Trim() ?? "";

        if (orderId <= 0 || reference.Length is < 1 or > 100)
            return BadRequest(new
            {
                message = "Enter a wallet transaction reference of 1 to 100 characters."
            });

        try
        {
            await using var connection = CreateConnection();
            await connection.OpenAsync(cancellationToken);

            await using var command = new SqlCommand(
                "dbo.KhayyamSubmitWalletReference", connection)
            {
                CommandType = CommandType.StoredProcedure
            };

            command.Parameters.Add("@UserId", SqlDbType.Int).Value = userId;
            command.Parameters.Add("@OrderId", SqlDbType.Int).Value = orderId;
            command.Parameters.Add("@Reference", SqlDbType.NVarChar, 100).Value = reference;

            var affected = await command.ExecuteScalarAsync(cancellationToken);

            if (affected is not int count || count == 0)
                return Conflict(new
                {
                    message = "This order cannot accept a new wallet reference."
                });

            return Ok(new
            {
                success = true,
                paymentStatus = "Pending",
                message = "Reference saved. The restaurant will verify the transfer."
            });
        }
        catch (SqlException exception) when (exception.Number is 2601 or 2627)
        {
            return Conflict(new
            {
                message = "This wallet reference has already been submitted."
            });
        }
    }

    [HttpGet("orders/{orderId:int}/card")]
    public async Task<IActionResult> CardPayment(
        int orderId,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);

        const string sql = """
            SELECT o.OrderNo
            FROM dbo.CheckoutOrder AS x
            INNER JOIN dbo.Customer AS c ON c.CustomerId = x.CustomerId
            INNER JOIN dbo.CustomerOrder AS o ON o.OrderId = x.OrderId
            WHERE x.OrderId = @OrderId
              AND c.UserId = @UserId
              AND o.Status <> N'Cancelled'
              AND EXISTS (
                  SELECT 1 FROM dbo.Payment AS p
                  WHERE p.OrderId = x.OrderId
                    AND p.Method = N'Card'
                    AND p.Status = N'Pending'
              );
            """;

        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add("@OrderId", SqlDbType.Int).Value = orderId;
        command.Parameters.Add("@UserId", SqlDbType.Int).Value = userId;

        if (await command.ExecuteScalarAsync(cancellationToken) is not string orderNo)
            return NotFound(new { message = "No pending card order was found." });

        return new ContentResult
        {
            StatusCode = StatusCodes.Status503ServiceUnavailable,
            ContentType = "text/plain; charset=utf-8",
            Content = $"Order {orderNo} was saved. Card payment is pending because "
                + "a card provider has not been connected. No charge was made."
        };
    }

    private async Task<IActionResult> ReadCheckout(
        string? deliveryType,
        CheckoutLine?[]? lines,
        Guid? requestKey,
        string? address,
        string? paymentMethod,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        if (deliveryType is not ("Standard" or "Express"))
            return BadRequest(new { message = "Choose Standard or Express delivery." });

        if (lines is null || lines.Length is < 1 or > 100
            || lines.Any(line => line is null
                || line.ItemId <= 0
                || line.Quantity is < 1 or > 20))
        {
            return BadRequest(new { message = "The cart contains an invalid dish or quantity." });
        }

        var sortedLines = lines.OfType<CheckoutLine>()
            .OrderBy(line => line.ItemId)
            .ToArray();

        if (sortedLines.Select(line => line.ItemId).Distinct().Count() != sortedLines.Length)
            return BadRequest(new { message = "Each dish should appear only once in the cart." });

        try
        {
            await using var connection = CreateConnection();
            await connection.OpenAsync(cancellationToken);

            await using var command = new SqlCommand("dbo.KhayyamCheckout", connection)
            {
                CommandType = CommandType.StoredProcedure
            };

            command.Parameters.Add("@UserId", SqlDbType.Int).Value = userId;
            command.Parameters.Add("@DeliveryType", SqlDbType.NVarChar, 20).Value = deliveryType;
            command.Parameters.Add("@Lines", SqlDbType.NVarChar, -1).Value =
                JsonSerializer.Serialize(sortedLines);
            command.Parameters.Add("@RequestKey", SqlDbType.UniqueIdentifier).Value =
                (object?)requestKey ?? DBNull.Value;
            command.Parameters.Add("@Address", SqlDbType.NVarChar, 250).Value =
                (object?)address ?? DBNull.Value;
            command.Parameters.Add("@PaymentMethod", SqlDbType.NVarChar, 30).Value =
                (object?)paymentMethod ?? DBNull.Value;

            await using var reader = await command.ExecuteReaderAsync(cancellationToken);

            if (!await reader.ReadAsync(cancellationToken))
                return Problem("The database did not return a checkout result.");

            if (requestKey.HasValue)
            {
                return Ok(new
                {
                    orderId = reader.GetInt32(reader.GetOrdinal("orderId")),
                    orderNo = reader.GetString(reader.GetOrdinal("orderNo")),
                    total = reader.GetDecimal(reader.GetOrdinal("total")),
                    paymentStatus = "Pending"
                });
            }

            return Ok(new
            {
                subtotal = reader.GetDecimal(reader.GetOrdinal("subtotal")),
                deliveryCharge = reader.GetDecimal(reader.GetOrdinal("deliveryCharge")),
                tax = reader.GetDecimal(reader.GetOrdinal("tax")),
                total = reader.GetDecimal(reader.GetOrdinal("total"))
            });
        }
        catch (SqlException exception) when (exception.Number is 51001 or 51002 or 51003)
        {
            return exception.Number switch
            {
                51001 => BadRequest(new { message = exception.Message }),
                51002 => StatusCode(StatusCodes.Status403Forbidden, new
                {
                    message = exception.Message
                }),
                _ => Conflict(new { message = exception.Message })
            };
        }
    }

    private bool TryGetUserId(out int userId)
    {
        return int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out userId)
            && userId > 0;
    }

    private SqlConnection CreateConnection()
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("DefaultConnection is missing.");

        return new SqlConnection(connectionString);
    }
}