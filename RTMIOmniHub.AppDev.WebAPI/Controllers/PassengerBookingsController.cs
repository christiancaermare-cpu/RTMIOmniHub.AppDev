using System.Security.Claims;
using System.Text.RegularExpressions;
using Dapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace RTMIOmniHub.AppDev.WebAPI.Controllers;

public record PassengerBookRequest(long TripId, string? SeatNumber, string? PassengerName, string? PassengerEmail, string? PassengerPhone);

[Authorize]   // any logged-in user; every query is limited to their own User Id from the token
[ApiController]
[Route("api/Passenger")]
public class PassengerBookingsController : ControllerBase
{
    private readonly string _connStr;

    public PassengerBookingsController(IConfiguration config)
    {
        _connStr = config.GetConnectionString("SystemDb")
            ?? throw new InvalidOperationException("Connection string 'SystemDb' is missing.");
    }

    private static IEnumerable<Dictionary<string, object?>> ToCamel(IEnumerable<dynamic> rows) =>
        rows.Select(r => ((IDictionary<string, object>)r)
            .ToDictionary(k => char.ToLowerInvariant(k.Key[0]) + k.Key[1..], k => (object?)k.Value));

    private long? CurrentUserId()
    {
        var idText = User.FindFirst(ClaimTypes.NameIdentifier)?.Value
                     ?? User.FindFirst("sub")?.Value
                     ?? User.FindFirst("userId")?.Value;
        return long.TryParse(idText, out var id) ? id : null;
    }

    // Finds the "cancelled" spelling your database accepts (from the table's CHECK rule)
    private static async Task<string> CancelledValue(SqlConnection conn, string table, System.Data.IDbTransaction? tx = null)
    {
        var defs = await conn.QueryAsync<string>(
            "SELECT definition FROM sys.check_constraints WHERE parent_object_id = OBJECT_ID(@T);",
            new { T = "dbo." + table }, tx);

        var values = defs
            .Where(d => d.Contains("Status", StringComparison.OrdinalIgnoreCase))
            .SelectMany(d => Regex.Matches(d, "'([^']*)'").Select(m => m.Groups[1].Value));

        return values.FirstOrDefault(v => v.StartsWith("cancel", StringComparison.OrdinalIgnoreCase)) ?? "cancelled";
    }

    // ───────────── TRIPS ─────────────
    [HttpGet("trips")]
    public async Task<IActionResult> GetTrips()
    {
        await using var conn = new SqlConnection(_connStr);
        return Ok(ToCamel(await conn.QueryAsync("SELECT * FROM dbo.Trips ORDER BY [Trip Id] DESC;")));
    }

    // ───────────── BOOKINGS ─────────────
    [HttpGet("bookings")]
    public async Task<IActionResult> GetMyBookings()
    {
        var uid = CurrentUserId();
        if (uid is null) return Unauthorized();

        await using var conn = new SqlConnection(_connStr);
        const string sql = @"
            SELECT [Booking Id] AS BookingId, [Booking Reference] AS BookingReference, [Trip Id] AS TripId,
                   [Passenger Name] AS PassengerName, [Seat Count] AS SeatCount,
                   [Total Amount] AS TotalAmount, Status, [Booked At] AS BookedAt
            FROM dbo.Bookings
            WHERE [User Id] = @Uid
            ORDER BY [Booking Id] DESC;";
        return Ok(ToCamel(await conn.QueryAsync(sql, new { Uid = uid })));
    }


    [HttpPost("bookings")]
    public async Task<IActionResult> Book([FromBody] PassengerBookRequest req)
    {
        var uid = CurrentUserId();
        if (uid is null) return Unauthorized();

        var seats = (req.SeatNumber ?? "")
            .Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => s.ToUpperInvariant())
            .Distinct()
            .ToList();

        if (req.TripId <= 0) return BadRequest(new { message = "Trip ID is required." });
        if (seats.Count == 0) return BadRequest(new { message = "Enter at least one seat number (example: S01 or S01, S02)." });

        await using var conn = new SqlConnection(_connStr);
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();

        try
        {
            var fare = await conn.QueryFirstOrDefaultAsync<decimal?>(
                "SELECT Fare FROM dbo.Trips WHERE [Trip Id] = @TripId;", new { req.TripId }, tx);
            if (fare is null) return NotFound(new { message = "Trip not found." });

            var me = await conn.QueryFirstOrDefaultAsync<(string Username, string? Mobile)>(
                "SELECT Username, [Mobile Number] FROM dbo.Users WHERE [User ID] = @Uid;", new { Uid = uid }, tx);
            var passengerName = string.IsNullOrWhiteSpace(req.PassengerName) ? me.Username : req.PassengerName.Trim();
            var phone = string.IsNullOrWhiteSpace(req.PassengerPhone) ? me.Mobile : req.PassengerPhone.Trim();

            // Seat check (locked so two people can't take the same seat at once)
            var cancelledTicket = await CancelledValue(conn, "Tickets", tx);
            var taken = (await conn.QueryAsync<string>(
                @"SELECT [Seat Number] FROM dbo.Tickets WITH (UPDLOCK, HOLDLOCK)
                  WHERE [Trip Id] = @TripId AND Status <> @Cancelled;",
                new { req.TripId, Cancelled = cancelledTicket }, tx))
                .Select(s => s.ToUpperInvariant()).ToHashSet();

            var clash = seats.Where(taken.Contains).ToList();
            if (clash.Count > 0)
                return Conflict(new { message = $"Seat already taken: {string.Join(", ", clash)}." });

            var total = fare.Value * seats.Count;
            var bookingRef = $"BK-{DateTime.UtcNow:yyyyMMdd}-{Random.Shared.Next(1000, 9999)}";

            var bookingId = await conn.ExecuteScalarAsync<long>(@"
                INSERT INTO dbo.Bookings
                    ([Booking Reference], [Trip Id], [User Id], [Created By User Id],
                     [Passenger Name], [Passenger Email], [Passenger Phone],
                     [Seat Count], [Total Amount], Status, [Booked At])
                OUTPUT INSERTED.[Booking Id]
                VALUES
                    (@Ref, @TripId, @Uid, @Uid, @Name, @Email, @Phone,
                     @SeatCount, @Total, 'pending', SYSDATETIMEOFFSET());",
                new
                {
                    Ref = bookingRef,
                    req.TripId,
                    Uid = uid,
                    Name = passengerName,
                    Email = string.IsNullOrWhiteSpace(req.PassengerEmail) ? null : req.PassengerEmail.Trim(),
                    Phone = phone,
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
                        (@BookingId, @TripId, @TicketNumber, @Seat,
                         @Name, @Fare, 'issued', SYSDATETIMEOFFSET());",
                    new
                    {
                        BookingId = bookingId,
                        req.TripId,
                        TicketNumber = $"TKT-{bookingId}-{seat}-{Random.Shared.Next(100, 999)}",
                        Seat = seat,
                        Name = passengerName,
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

   
}