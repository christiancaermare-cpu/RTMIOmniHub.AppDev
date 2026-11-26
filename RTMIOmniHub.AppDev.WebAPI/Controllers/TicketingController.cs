using Dapper;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using RTMIOmniHub.AppDev.WebAPI.DTOs;

namespace RTMIOmniHub.AppDev.WebAPI.Controllers;

[ApiController]
[Route("api/[controller]")]
public class TicketingController : ControllerBase
{
    private readonly string _connStr;

    public TicketingController(IConfiguration config)
    {
        _connStr = config.GetConnectionString("SystemDb")
            ?? throw new InvalidOperationException("Connection string 'SystemDb' is missing.");
    }

    [HttpPost("bookings")]
    public async Task<IActionResult> CreateBooking([FromBody] CreateBookingRequest req)
    {
        if (req.SeatCount <= 0 || string.IsNullOrWhiteSpace(req.PassengerName))
            return BadRequest(new { message = "Passenger name and positive seat count are required." });

        await using var conn = new SqlConnection(_connStr);
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();

        try
        {
            var fare = await conn.QueryFirstOrDefaultAsync<decimal?>(
                "SELECT Fare FROM dbo.Trips WHERE [Trip Id] = @TripId;",
                new { req.TripId }, tx);

            if (fare is null)
                return NotFound(new { message = "Trip not found." });

            var totalAmount = fare.Value * req.SeatCount;
            var bookingRef = $"BK-{DateTime.UtcNow:yyyyMMdd}-{Random.Shared.Next(1000, 9999)}";

            const string insertBookingSql = @"
                INSERT INTO dbo.Bookings
                    ([Booking Reference], [Trip Id], [User Id], [Created By User Id],
                     [Passenger Name], [Passenger Email], [Passenger Phone],
                     [Seat Count], [Total Amount], Status, [Booked At])
                OUTPUT INSERTED.[Booking Id]
                VALUES
                    (@BookingReference, @TripId, @UserId, @CreatedByUserId,
                     @PassengerName, @PassengerEmail, @PassengerPhone,
                     @SeatCount, @TotalAmount, 'pending', SYSDATETIMEOFFSET());";

            var bookingId = await conn.ExecuteScalarAsync<long>(insertBookingSql, new
            {
                BookingReference = bookingRef,
                req.TripId,
                req.UserId,
                req.CreatedByUserId,
                req.PassengerName,
                req.PassengerEmail,
                req.PassengerPhone,
                req.SeatCount,
                TotalAmount = totalAmount
            }, tx);

            var seats = req.SeatNumbers is { Count: > 0 }
                ? req.SeatNumbers
                : Enumerable.Range(1, req.SeatCount).Select(i => $"S{i:00}").ToList();

            const string insertTicketSql = @"
                INSERT INTO dbo.Tickets
                    ([Booking Id], [Trip Id], [Ticket Number], [Seat Number],
                     [Passenger Name], [Fare Paid], Status, [Issued At])
                VALUES
                    (@BookingId, @TripId, @TicketNumber, @SeatNumber,
                     @PassengerName, @FarePaid, 'issued', SYSDATETIMEOFFSET());";

            foreach (var seat in seats)
            {
                var ticketNo = $"TKT-{bookingId}-{seat}-{Random.Shared.Next(100, 999)}";
                await conn.ExecuteAsync(insertTicketSql, new
                {
                    BookingId = bookingId,
                    req.TripId,
                    TicketNumber = ticketNo,
                    SeatNumber = seat,
                    req.PassengerName,
                    FarePaid = fare.Value
                }, tx);
            }

            await tx.CommitAsync();

            return Ok(new
            {
                bookingId,
                bookingReference = bookingRef,
                totalAmount,
                seatsIssued = seats
            });
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    [HttpPost("payments")]
    public async Task<IActionResult> RecordPayment([FromBody] RecordPaymentRequest req)
    {
        await using var conn = new SqlConnection(_connStr);
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();

        try
        {
            var receiptNo = $"RCP-{DateTime.UtcNow:yyyyMMdd}-{Random.Shared.Next(10000, 99999)}";

            const string insertPaymentSql = @"
                INSERT INTO dbo.Payments
                    ([Booking Id], [Recorded By User Id], [Receipt Number], Amount,
                     Currency, [Payment Method], [Provider Transaction Ref],
                     Status, [Paid At], [Created At])
                OUTPUT INSERTED.[Payment Id]
                VALUES
                    (@BookingId, @RecordedByUserId, @ReceiptNumber, @Amount,
                     'PHP', @PaymentMethod, @ProviderTransactionRef,
                     'completed', SYSDATETIMEOFFSET(), SYSDATETIMEOFFSET());";

            var paymentId = await conn.ExecuteScalarAsync<long>(insertPaymentSql, new
            {
                req.BookingId,
                req.RecordedByUserId,
                ReceiptNumber = receiptNo,
                req.Amount,
                req.PaymentMethod,
                req.ProviderTransactionRef
            }, tx);

            await conn.ExecuteAsync(
                "UPDATE dbo.Bookings SET Status = 'confirmed' WHERE [Booking Id] = @BookingId;",
                new { req.BookingId }, tx);

            await tx.CommitAsync();

            return Ok(new
            {
                paymentId,
                receiptNumber = receiptNo,
                status = "completed"
            });
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }
}