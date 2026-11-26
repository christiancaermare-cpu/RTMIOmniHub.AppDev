using Dapper;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using RTMIOmniHub.AppDev.WebAPI.DTOs;

namespace RTMIOmniHub.AppDev.WebAPI.Controllers;

[ApiController]
[Route("api/[controller]")]
public class DispatcherController : ControllerBase
{
    private readonly string _connStr;

    public DispatcherController(IConfiguration config)
    {
        _connStr = config.GetConnectionString("SystemDb")
            ?? throw new InvalidOperationException("Connection string 'SystemDb' is missing.");
    }

    [HttpGet("trips")]
    public async Task<IActionResult> GetTrips([FromQuery] DateOnly? date = null)
    {
        await using var conn = new SqlConnection(_connStr);

        const string sql = @"
            SELECT
                t.[Trip Id]              AS TripId,
                t.[Schedule Id]          AS ScheduleId,
                t.[Route Id]             AS RouteId,
                r.[Route Code]           AS RouteCode,
                r.Origin                 AS Origin,
                r.Destination            AS Destination,
                t.[Trip Date]            AS TripDate,
                t.[Scheduled Departure]  AS ScheduledDeparture,
                t.[Scheduled Arrival]    AS ScheduledArrival,
                t.[Actual Departure]     AS ActualDeparture,
                t.[Actual Arrival]       AS ActualArrival,
                t.Fare                   AS Fare,
                t.Status                 AS Status
            FROM dbo.Trips t
            INNER JOIN dbo.Routes r ON t.[Route Id] = r.[Route Id]
            WHERE (@TripDate IS NULL OR t.[Trip Date] = @TripDate)
            ORDER BY t.[Scheduled Departure];";

        var trips = await conn.QueryAsync(sql, new { TripDate = date?.ToDateTime(TimeOnly.MinValue) });
        return Ok(trips);
    }

    [HttpPost("assign-bus")]
    public async Task<IActionResult> AssignBus([FromBody] AssignBusRequest req)
    {
        await using var conn = new SqlConnection(_connStr);

        const string sql = @"
            INSERT INTO dbo.BusAssignments
                ([Trip Id], [Bus Id], [Assigned By User Id], [Assigned At], Status)
            OUTPUT INSERTED.[Bus Assignment Id]
            VALUES
                (@TripId, @BusId, @AssignedByUserId, SYSDATETIMEOFFSET(), 'assigned');";

        var id = await conn.ExecuteScalarAsync<long>(sql, req);
        return Ok(new { busAssignmentId = id });
    }

    [HttpPost("assign-driver")]
    public async Task<IActionResult> AssignDriver([FromBody] AssignDriverRequest req)
    {
        await using var conn = new SqlConnection(_connStr);

        const string sql = @"
            INSERT INTO dbo.DriverAssignments
                ([Trip Id], [Employee Id], [Assignment Role], [Assigned At], Status)
            OUTPUT INSERTED.[Driver Assignment Id]
            VALUES
                (@TripId, @EmployeeId, @AssignmentRole, SYSDATETIMEOFFSET(), 'assigned');";

        var id = await conn.ExecuteScalarAsync<long>(sql, new
        {
            req.TripId,
            req.EmployeeId,
            AssignmentRole = string.IsNullOrWhiteSpace(req.AssignmentRole) ? "driver" : req.AssignmentRole
        });

        return Ok(new { driverAssignmentId = id });
    }

    [HttpPut("trips/{tripId:long}/times")]
    public async Task<IActionResult> UpdateTripTimes(long tripId, [FromBody] UpdateTripTimesRequest req)
    {
        await using var conn = new SqlConnection(_connStr);

        const string sql = @"
            UPDATE dbo.Trips
            SET
                [Actual Departure] = COALESCE(@ActualDeparture, [Actual Departure]),
                [Actual Arrival]   = COALESCE(@ActualArrival, [Actual Arrival]),
                Status             = COALESCE(@Status, Status)
            WHERE [Trip Id] = @TripId;";

        var rows = await conn.ExecuteAsync(sql, new
        {
            TripId = tripId,
            req.ActualDeparture,
            req.ActualArrival,
            req.Status
        });

        if (rows == 0) return NotFound(new { message = "Trip not found." });
        return Ok(new { updated = rows });
    }
}