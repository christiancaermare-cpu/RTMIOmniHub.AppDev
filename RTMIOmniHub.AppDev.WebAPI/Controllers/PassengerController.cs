using Dapper;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace RTMIOmniHub.AppDev.WebAPI.Controllers;

[ApiController]
[Route("api/[controller]")]
public class PassengerController : ControllerBase
{
    private readonly string _connStr;

    public PassengerController(IConfiguration config)
    {
        _connStr = config.GetConnectionString("SystemDb")
            ?? throw new InvalidOperationException("Connection string 'SystemDb' is missing.");
    }

    [HttpGet("routes")]
    public async Task<IActionResult> GetActiveRoutes()
    {
        await using var conn = new SqlConnection(_connStr);

        const string sql = @"
            SELECT
                [Route Id]                   AS RouteId,
                [Route Code]                 AS RouteCode,
                Origin                       AS Origin,
                Destination                  AS Destination,
                [Distance Km]                AS DistanceKm,
                [Estimated Duration Minutes] AS EstimatedDurationMinutes,
                [Base Fare]                  AS BaseFare
            FROM dbo.Routes
            WHERE [Is Active] = 1
            ORDER BY [Route Code];";

        return Ok(await conn.QueryAsync(sql));
    }

    [HttpGet("bookings/{userId:long}")]
    public async Task<IActionResult> GetUserBookings(long userId)
    {
        await using var conn = new SqlConnection(_connStr);

        const string sql = @"
            SELECT
                b.[Booking Id]        AS BookingId,
                b.[Booking Reference] AS BookingReference,
                b.[Trip Id]           AS TripId,
                b.[Passenger Name]    AS PassengerName,
                b.[Seat Count]        AS SeatCount,
                b.[Total Amount]      AS TotalAmount,
                b.Status              AS Status,
                b.[Booked At]         AS BookedAt
            FROM dbo.Bookings b
            WHERE b.[User Id] = @UserId
            ORDER BY b.[Booked At] DESC;";

        return Ok(await conn.QueryAsync(sql, new { UserId = userId }));
    }

    [HttpGet("announcements")]
    public async Task<IActionResult> GetAnnouncements()
    {
        await using var conn = new SqlConnection(_connStr);

        const string sql = @"
            SELECT
                [Announcement Id] AS AnnouncementId,
                [Route Id]        AS RouteId,
                [Trip Id]           AS TripId,
                Title             AS Title,
                Message           AS Message,
                Category          AS Category,
                [Starts At]       AS StartsAt,
                [Expires At]      AS ExpiresAt
            FROM dbo.Announcements
            WHERE [Is Published] = 1
              AND ([Expires At] IS NULL OR [Expires At] >= SYSDATETIMEOFFSET())
            ORDER BY [Starts At] DESC;";

        return Ok(await conn.QueryAsync(sql));
    }
}