using Dapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace RTMIOmniHub.AppDev.WebAPI.Controllers;

[Authorize]   // any logged-in user
[ApiController]
[Route("api/PassengerInfo")]
public class PassengerInfoController : ControllerBase
{
    private readonly string _connStr;

    public PassengerInfoController(IConfiguration config)
    {
        _connStr = config.GetConnectionString("SystemDb")
            ?? throw new InvalidOperationException("Connection string 'SystemDb' is missing.");
    }

    private static IEnumerable<Dictionary<string, object?>> ToCamel(IEnumerable<dynamic> rows) =>
        rows.Select(r => ((IDictionary<string, object>)r)
            .ToDictionary(k => char.ToLowerInvariant(k.Key[0]) + k.Key[1..], k => (object?)k.Value));

    // Active routes with their next scheduled departure (used by "Search bus" and "Estimated times")
    [HttpGet("routes")]
    public async Task<IActionResult> GetRoutes()
    {
        await using var conn = new SqlConnection(_connStr);

        const string sql = @"
            SELECT r.[Route Id]                    AS RouteId,
                   r.[Route Code]                  AS RouteCode,
                   r.Origin                        AS Origin,
                   r.Destination                   AS Destination,
                   r.[Distance Km]                 AS DistanceKm,
                   r.[Estimated Duration Minutes]  AS EstimatedDurationMinutes,
                   r.[Base Fare]                   AS BaseFare,
                   nx.[Scheduled Departure]        AS NextDeparture,
                   nx.[Scheduled Arrival]          AS NextArrival
            FROM dbo.Routes r
            OUTER APPLY (
                SELECT TOP 1 t.[Scheduled Departure], t.[Scheduled Arrival]
                FROM dbo.Trips t
                WHERE t.[Route Id] = r.[Route Id]
                  AND t.[Scheduled Departure] >= SYSDATETIMEOFFSET()
                ORDER BY t.[Scheduled Departure]
            ) nx
            WHERE r.[Is Active] = 1
            ORDER BY r.Origin, r.Destination;";

        return Ok(ToCamel(await conn.QueryAsync(sql)));
    }
}