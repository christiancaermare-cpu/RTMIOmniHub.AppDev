using Dapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using System.Text.Json;
using RTMIOmniHub.AppDev.WebAPI.Services;

namespace RTMIOmniHub.AppDev.WebAPI.Controllers;

public record StaffBookRequest(long TripId, string? PassengerName, string? PassengerEmail, string? PassengerPhone, string? SeatNumber);
public record StaffPaymentRequest(long BookingId, decimal Amount, string? PaymentMethod, string? ProviderTransactionRef);

[Authorize(Roles = "Ticketing Admin,TicketingAdmin,Ticketing,Super Admin,SuperAdmin")]
[ApiController]
[Route("api/TicketingOps")]
public class TicketingOpsController : ControllerBase
{
    private readonly string _connStr;

    public TicketingOpsController(IConfiguration config)
    {
        _connStr = config.GetConnectionString("SystemDb")
            ?? throw new InvalidOperationException("Connection string 'SystemDb' is missing.");
    }

    // ───────────── LISTS ─────────────
    [HttpGet("trip-options")]
    public async Task<IActionResult> TripOptions()
    {
        await using var conn = new SqlConnection(_connStr);
        return Ok(await DbHelpers.TripOptions(conn));
    }

    [HttpGet("tickets")]
    public async Task<IActionResult> GetTickets()
    {
        await using var conn = new SqlConnection(_connStr);
        const string sql = @"
            SELECT b.[Booking Id] AS BookingId, b.[Booking Reference] AS BookingReference,
                   t.[Ticket Number] AS TicketNumber, t.[Trip Id] AS TripId,
                   t.[Seat Number] AS SeatNumber, t.[Passenger Name] AS PassengerName,
                   t.[Fare Paid] AS FarePaid, t.Status, t.[Issued At] AS IssuedAt
            FROM dbo.Tickets t
            JOIN dbo.Bookings b ON b.[Booking Id] = t.[Booking Id]
            ORDER BY t.[Issued At] DESC;";
        return Ok(DbHelpers.ToCamel(await conn.QueryAsync(sql)));
    }

    [HttpGet("bookings")]
    public async Task<IActionResult> GetBookings()
    {
        await using var conn = new SqlConnection(_connStr);
        const string sql = @"
            SELECT [Booking Id] AS BookingId, [Booking Reference] AS BookingReference, [Trip Id] AS TripId,
                   [Passenger Name] AS PassengerName, [Passenger Phone] AS PassengerPhone,
                   [Seat Count] AS SeatCount, [Total Amount] AS TotalAmount, Status, [Booked At] AS BookedAt
            FROM dbo.Bookings
            ORDER BY [Booking Id] DESC;";
        return Ok(DbHelpers.ToCamel(await conn.QueryAsync(sql)));
    }

    [HttpGet("payments")]
    public async Task<IActionResult> GetPayments()
    {
        await using var conn = new SqlConnection(_connStr);
        const string sql = @"
            SELECT p.[Payment Id] AS PaymentId, b.[Booking Reference] AS BookingReference,
                   p.[Receipt Number] AS ReceiptNumber, p.Amount, p.Currency,
                   p.[Payment Method] AS PaymentMethod, p.Status, p.[Paid At] AS PaidAt
            FROM dbo.Payments p
            JOIN dbo.Bookings b ON b.[Booking Id] = p.[Booking Id]
            ORDER BY p.[Payment Id] DESC;";
        return Ok(DbHelpers.ToCamel(await conn.QueryAsync(sql)));
    }

    [HttpGet("payments/methods")]
    public async Task<IActionResult> PaymentMethods()
    {
        await using var conn = new SqlConnection(_connStr);
        var allowed = await DbHelpers.AllowedValues(conn, "Payments", "Payment Method");
        if (allowed.Count == 0) allowed = new List<string> { "Cash", "GCash", "Card", "BankTransfer" };
        return Ok(allowed.Select(a => new { value = a, label = DbHelpers.Pretty(a) }));
    }

    [HttpGet("passengers")]
    public async Task<IActionResult> GetPassengers()
    {
        await using var conn = new SqlConnection(_connStr);
        const string sql = @"
            SELECT [User ID] AS UserId, Username, [Mobile Number] AS MobileNumber,
                   [Is Active] AS IsActive, [Created At] AS CreatedAt
            FROM dbo.Users
            WHERE [Role ID] = 1
            ORDER BY [User ID] DESC;";
        return Ok(DbHelpers.ToCamel(await conn.QueryAsync(sql)));
    }

    // ───────────── VERIFY ─────────────
    [HttpGet("tickets/verify")]
    public async Task<IActionResult> VerifyGet()
    {
        await using var conn = new SqlConnection(_connStr);
        return Ok(await DbHelpers.VerifyTicket(conn, DbHelpers.FirstQueryValue(Request.Query)));
    }

    [HttpPost("tickets/verify")]
    public async Task<IActionResult> VerifyPost([FromBody] JsonElement body)
    {
        await using var conn = new SqlConnection(_connStr);
        return Ok(await DbHelpers.VerifyTicket(conn, DbHelpers.FirstBodyValue(body)));
    }

    // ───────────── SELL A TICKET (booking + seats) ─────────────
    [HttpPost("bookings")]
    public async Task<IActionResult> Book([FromBody] StaffBookRequest req)
    {
        var uid = DbHelpers.UserId(User);
        if (uid is null) return Unauthorized();
        if (req.TripId <= 0) return BadRequest(new { message = "Choose a trip." });
        if (string.IsNullOrWhiteSpace(req.PassengerName)) return BadRequest(new { message = "Passenger name is required." });

        var seats = (req.SeatNumber ?? "")
            .Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => s.ToUpperInvariant()).Distinct().ToList();
        if (seats.Count == 0) return BadRequest(new { message = "Enter at least one seat number (example: S01 or S01, S02)." });

        await using var conn = new SqlConnection(_connStr);
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();

        try
        {
            var fare = await conn.QueryFirstOrDefaultAsync<decimal?>(
                "SELECT Fare FROM dbo.Trips WHERE [Trip Id] = @TripId;", new { req.TripId }, tx);
            if (fare is null) return NotFound(new { message = "Trip not found." });

            var cancelledTicket = await DbHelpers.PickAllowed(conn, "Tickets", "Status", tx, "cancel") ?? "cancelled";
            var taken = (await conn.QueryAsync<string>(
                @"SELECT [Seat Number] FROM dbo.Tickets WITH (UPDLOCK, HOLDLOCK)
                  WHERE [Trip Id] = @TripId AND Status <> @Cancelled;",
                new { req.TripId, Cancelled = cancelledTicket }, tx))
                .Select(s => s.ToUpperInvariant()).ToHashSet();

            var clash = seats.Where(taken.Contains).ToList();
            if (clash.Count > 0) return Conflict(new { message = $"Seat already taken: {string.Join(", ", clash)}." });

            var name = req.PassengerName.Trim();
            var total = fare.Value * seats.Count;
            var bookingRef = $"BK-{DateTime.UtcNow:yyyyMMdd}-{Random.Shared.Next(1000, 9999)}";

            var bookingId = await conn.ExecuteScalarAsync<long>(@"
                INSERT INTO dbo.Bookings
                    ([Booking Reference], [Trip Id], [User Id], [Created By User Id],
                     [Passenger Name], [Passenger Email], [Passenger Phone],
                     [Seat Count], [Total Amount], Status, [Booked At])
                OUTPUT INSERTED.[Booking Id]
                VALUES
                    (@Ref, @TripId, NULL, @Uid, @Name, @Email, @Phone,
                     @SeatCount, @Total, 'pending', SYSDATETIMEOFFSET());",
                new
                {
                    Ref = bookingRef,
                    req.TripId,
                    Uid = uid,
                    Name = name,
                    Email = string.IsNullOrWhiteSpace(req.PassengerEmail) ? null : req.PassengerEmail.Trim(),
                    Phone = string.IsNullOrWhiteSpace(req.PassengerPhone) ? null : req.PassengerPhone.Trim(),
                    SeatCount = seats.Count,
                    Total = total
                }, tx);

            foreach (var seat in seats)
            {
                await conn.ExecuteAsync(@"
                    INSERT INTO dbo.Tickets
                        ([Booking Id], [Trip Id], [Ticket Number], [Seat Number],
                         [Passenger Name], [Fare Paid], Status, [Issued At])
                    VALUES
                        (@BookingId, @TripId, @TicketNumber, @Seat, @Name, @Fare, 'issued', SYSDATETIMEOFFSET());",
                    new
                    {
                        BookingId = bookingId,
                        req.TripId,
                        TicketNumber = $"TKT-{bookingId}-{seat}-{Random.Shared.Next(100, 999)}",
                        Seat = seat,
                        Name = name,
                        Fare = fare.Value
                    }, tx);
            }

            await tx.CommitAsync();
            return Ok(new { bookingId, bookingReference = bookingRef, totalAmount = total, seats });
        }
        catch (SqlException ex)
        {
            await tx.RollbackAsync();
            return BadRequest(new { message = ex.Message });
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    [HttpPost("bookings/{id:long}/cancel")]
    public async Task<IActionResult> Cancel(long id)
    {
        await using var conn = new SqlConnection(_connStr);
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();

        try
        {
            var status = await conn.QueryFirstOrDefaultAsync<string>(
                "SELECT Status FROM dbo.Bookings WHERE [Booking Id] = @Id;", new { Id = id }, tx);
            if (status is null) return NotFound(new { message = "Booking not found." });

            var cancelledBooking = await DbHelpers.PickAllowed(conn, "Bookings", "Status", tx, "cancel") ?? "cancelled";
            if (status.Equals(cancelledBooking, StringComparison.OrdinalIgnoreCase))
                return BadRequest(new { message = "This booking is already cancelled." });

            var cancelledTicket = await DbHelpers.PickAllowed(conn, "Tickets", "Status", tx, "cancel") ?? "cancelled";

            await conn.ExecuteAsync("UPDATE dbo.Bookings SET Status = @S WHERE [Booking Id] = @Id;",
                new { S = cancelledBooking, Id = id }, tx);
            await conn.ExecuteAsync("UPDATE dbo.Tickets SET Status = @S WHERE [Booking Id] = @Id;",
                new { S = cancelledTicket, Id = id }, tx);

            await tx.CommitAsync();
            return NoContent();
        }
        catch (SqlException ex)
        {
            await tx.RollbackAsync();
            return BadRequest(new { message = ex.Message });
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    // ───────────── RECORD A PAYMENT ─────────────
    [HttpPost("payments")]
    public async Task<IActionResult> RecordPayment([FromBody] StaffPaymentRequest req)
    {
        var uid = DbHelpers.UserId(User);
        if (uid is null) return Unauthorized();
        if (req.BookingId <= 0) return BadRequest(new { message = "Choose a booking." });
        if (req.Amount <= 0) return BadRequest(new { message = "Amount must be greater than zero." });
        if (string.IsNullOrWhiteSpace(req.PaymentMethod)) return BadRequest(new { message = "Choose a payment method." });

        await using var conn = new SqlConnection(_connStr);
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();

        try
        {
            var exists = await conn.ExecuteScalarAsync<int>(
                "SELECT COUNT(1) FROM dbo.Bookings WHERE [Booking Id] = @Id;", new { Id = req.BookingId }, tx);
            if (exists == 0) return NotFound(new { message = "Booking not found." });

            var method = req.PaymentMethod.Trim();
            var methods = await DbHelpers.AllowedValues(conn, "Payments", "Payment Method", tx);
            if (methods.Count > 0)
            {
                var m = methods.FirstOrDefault(x => DbHelpers.Norm(x) == DbHelpers.Norm(method));
                if (m is null) return BadRequest(new { message = $"Payment method must be one of: {string.Join(", ", methods)}." });
                method = m;
            }

            var receiptNo = $"RCP-{DateTime.UtcNow:yyyyMMdd}-{Random.Shared.Next(10000, 99999)}";

            var paymentId = await conn.ExecuteScalarAsync<long>(@"
                INSERT INTO dbo.Payments
                    ([Booking Id], [Recorded By User Id], [Receipt Number], Amount,
                     Currency, [Payment Method], [Provider Transaction Ref],
                     Status, [Paid At], [Created At])
                OUTPUT INSERTED.[Payment Id]
                VALUES
                    (@BookingId, @Uid, @Receipt, @Amount,
                     'PHP', @Method, @Ref,
                     'completed', SYSDATETIMEOFFSET(), SYSDATETIMEOFFSET());",
                new
                {
                    req.BookingId,
                    Uid = uid,
                    Receipt = receiptNo,
                    req.Amount,
                    Method = method,
                    Ref = string.IsNullOrWhiteSpace(req.ProviderTransactionRef) ? null : req.ProviderTransactionRef.Trim()
                }, tx);

            var confirmed = await DbHelpers.PickAllowed(conn, "Bookings", "Status", tx, "confirm") ?? "confirmed";
            await conn.ExecuteAsync("UPDATE dbo.Bookings SET Status = @S WHERE [Booking Id] = @Id;",
                new { S = confirmed, Id = req.BookingId }, tx);

            await tx.CommitAsync();
            return Ok(new { paymentId, receiptNumber = receiptNo, status = "completed" });
        }
        catch (SqlException ex)
        {
            await tx.RollbackAsync();
            return BadRequest(new { message = ex.Message });
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }
}