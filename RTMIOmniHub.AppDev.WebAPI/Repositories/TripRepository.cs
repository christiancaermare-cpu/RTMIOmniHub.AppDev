using Dapper;
using Microsoft.Data.SqlClient;
using RTMIOmniHub.AppDev.WebAPI.Models;
using RTMIOmniHub.AppDev.WebAPI.Repositories.Interfaces;

namespace RTMIOmniHub.AppDev.WebAPI.Repositories;

public class TripRepository : ITripRepository
{
    private readonly string _connStr;

    public TripRepository(IConfiguration config)
    {
        _connStr = config.GetConnectionString("SystemDb")
            ?? throw new InvalidOperationException("Connection string 'SystemDb' is missing.");
    }

    private const string Select = @"
        SELECT t.[Trip Id]              AS TripId,
               r.[Route Code]           AS RouteCode,
               r.Origin                 AS Origin,
               r.Destination            AS Destination,
               t.[Scheduled Departure]  AS ScheduledDeparture,
               t.[Scheduled Arrival]    AS ScheduledArrival,
               t.Fare                   AS Fare,
               t.Status                 AS Status
        FROM dbo.Trips t
        JOIN dbo.Routes r ON r.[Route Id] = t.[Route Id]";

    public async Task<IReadOnlyList<TripRow>> GetUpcomingAsync(CancellationToken ct = default)
    {
        await using var conn = new SqlConnection(_connStr);
        var rows = await conn.QueryAsync<TripRow>(new CommandDefinition(
            Select + @"
            WHERE t.[Scheduled Departure] >= DATEADD(HOUR, -12, SYSDATETIMEOFFSET())
            ORDER BY t.[Scheduled Departure];",
            cancellationToken: ct));
        return rows.ToList();
    }

    public async Task<TripRow?> GetByIdAsync(long tripId, CancellationToken ct = default)
    {
        await using var conn = new SqlConnection(_connStr);
        return await conn.QueryFirstOrDefaultAsync<TripRow>(new CommandDefinition(
            Select + " WHERE t.[Trip Id] = @TripId;",
            new { TripId = tripId },
            cancellationToken: ct));
    }
}