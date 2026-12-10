using System.Text.Json;
using System.Text.RegularExpressions;
using Dapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using RTMIOmniHub.AppDev.WebAPI.DTOs;
using RTMIOmniHub.AppDev.WebAPI.Services;

namespace RTMIOmniHub.AppDev.WebAPI.Controllers;

public record CreateTripRequest(long RouteId, long? ScheduleId, DateTimeOffset ScheduledDeparture, decimal? Fare);

public class RouteFare
{
    public decimal BaseFare { get; set; }
    public int? Minutes { get; set; }
}

public class TripBrief
{
    public long TripId { get; set; }
    public string RouteCode { get; set; } = "";
    public string Origin { get; set; } = "";
    public string Destination { get; set; } = "";
    public object? Dep { get; set; }
}

[Authorize(Roles = "Dispatcher Admin,DispatcherAdmin,Dispatcher,Super Admin,SuperAdmin")]
[ApiController]
[Route("api/DispatcherOps")]
public class DispatcherOpsController : ControllerBase
{
    private readonly string _connStr;

    private static readonly Dictionary<string, string> Tables = new(StringComparer.OrdinalIgnoreCase)
    {
        ["bus-assignments"] = "BusAssignments",
        ["driver-assignments"] = "DriverAssignments",
        ["buses"] = "Buses",
        ["trips"] = "Trips"
    };

    public DispatcherOpsController(IConfiguration config)
    {
        _connStr = config.GetConnectionString("SystemDb")
            ?? throw new InvalidOperationException("Connection string 'SystemDb' is missing.");
    }

    private IActionResult Fail(Exception ex) => ex switch
    {
        SqlException { Number: 547 } => Conflict(new { message = "This record is used by other records, so it can't be removed." }),
        SqlException sql => BadRequest(new { message = sql.Message }),
        _ => BadRequest(new { message = ex.Message })
    };

    private static bool IsBuses(string resource) => resource.Equals("buses", StringComparison.OrdinalIgnoreCase);

    // ───────────── formatting helpers ─────────────
    private static string Fmt(object? v) => v switch
    {
        null => "",
        DateTimeOffset d => d.ToOffset(TimeSpan.FromHours(8)).ToString("MMM d, yyyy h:mm tt"),
        DateTime d => d.ToString("MMM d, yyyy h:mm tt"),
        TimeSpan t => t.ToString(@"hh\:mm"),
        _ => v.ToString() ?? ""
    };

    private static object? Get(Dictionary<string, object?> row, string key) =>
        row.FirstOrDefault(kv => kv.Key.Equals(key, StringComparison.OrdinalIgnoreCase)).Value;

    // Rows of any table as dropdown choices: optionId + a readable label
    private static async Task<List<Dictionary<string, object?>>> OptionRows(SqlConnection conn, string table)
    {
        var cols = await DbHelpers.Columns(conn, table);
        var idCol = cols.FirstOrDefault(c => c.IsIdentity)?.ColumnName ?? cols[0].ColumnName;
        var rows = await conn.QueryAsync($"SELECT * FROM dbo.[{table}] ORDER BY [{idCol}];");
        var list = DbHelpers.ToCamel(rows).ToList();
        var idKey = DbHelpers.Camel(idCol);

        var idLike = new Regex("(Id|ID)$");
        var audit = new Regex("^(createdAt|dateCreated|updatedAt|isActive)$", RegexOptions.IgnoreCase);

        foreach (var r in list)
        {
            r["optionId"] = Get(r, idKey);
            var parts = r.Where(kv => kv.Key != "optionId" && kv.Value is not null && kv.Value is not bool
                                      && !idLike.IsMatch(kv.Key) && !audit.IsMatch(kv.Key))
                         .Select(kv => Fmt(kv.Value))
                         .Where(s => s.Length > 0)
                         .Take(3)
                         .ToList();
            r["label"] = parts.Count > 0 ? string.Join(" · ", parts) : $"#{r["optionId"]}";
        }
        return list;
    }

    // ───────────── DROPDOWN LISTS ─────────────
    [HttpGet("trip-options")]
    public async Task<IActionResult> TripOptions()
    {
        await using var conn = new SqlConnection(_connStr);
        return Ok(await DbHelpers.TripOptions(conn));
    }

    [HttpGet("route-options")]
    public async Task<IActionResult> RouteOptions()
    {
        await using var conn = new SqlConnection(_connStr);
        const string sql = @"
            SELECT [Route Id] AS RouteId, [Route Code] AS RouteCode, Origin, Destination,
                   [Base Fare] AS BaseFare, [Estimated Duration Minutes] AS EstimatedDurationMinutes
            FROM dbo.Routes WHERE [Is Active] = 1 ORDER BY Origin, Destination;";
        return Ok(DbHelpers.ToCamel(await conn.QueryAsync(sql)));
    }

    [HttpGet("schedule-options")]
    public async Task<IActionResult> ScheduleOptions()
    {
        await using var conn = new SqlConnection(_connStr);
        return Ok(await OptionRows(conn, "Schedules"));
    }

    [HttpGet("bus-options")]
    public async Task<IActionResult> BusOptions()
    {
        await using var conn = new SqlConnection(_connStr);
        return Ok(await OptionRows(conn, "Buses"));
    }

    // ───────────── TRIPS ─────────────
    [HttpGet("trips")]
    public async Task<IActionResult> GetTrips()
    {
        await using var conn = new SqlConnection(_connStr);
        const string sql = @"
            SELECT t.[Trip Id] AS TripId, r.[Route Code] AS RouteCode, r.Origin AS Origin, r.Destination AS Destination,
                   t.[Scheduled Departure] AS ScheduledDeparture, t.[Scheduled Arrival] AS ScheduledArrival,
                   t.[Actual Departure] AS ActualDeparture, t.[Actual Arrival] AS ActualArrival,
                   t.Fare AS Fare, t.Status AS Status
            FROM dbo.Trips t
            JOIN dbo.Routes r ON r.[Route Id] = t.[Route Id]
            ORDER BY t.[Scheduled Departure] DESC;";
        return Ok(DbHelpers.ToCamel(await conn.QueryAsync(sql)));
    }

    [HttpPost("trips")]
    public async Task<IActionResult> CreateTrip([FromBody] CreateTripRequest req)
    {
        try
        {
            await using var conn = new SqlConnection(_connStr);

            var route = await conn.QueryFirstOrDefaultAsync<RouteFare>(
                "SELECT [Base Fare] AS BaseFare, [Estimated Duration Minutes] AS Minutes FROM dbo.Routes WHERE [Route Id] = @Id;",
                new { Id = req.RouteId });
            if (route is null) return NotFound(new { message = "Route not found." });

            if (req.ScheduledDeparture < DateTimeOffset.UtcNow.AddMinutes(-5))
                return BadRequest(new { message = "The departure must be in the future." });

            var status = await DbHelpers.PickAllowed(conn, "Trips", "Status", null, "schedul", "pending", "open", "new")
                         ?? (await DbHelpers.AllowedValues(conn, "Trips", "Status")).FirstOrDefault()
                         ?? "scheduled";

            var dep = req.ScheduledDeparture;
            var arr = dep.AddMinutes(route.Minutes ?? 120);
            var tripDate = dep.ToOffset(TimeSpan.FromHours(8)).Date;

            var id = await conn.ExecuteScalarAsync<long>(@"
                INSERT INTO dbo.Trips
                    ([Schedule Id], [Route Id], [Trip Date], [Scheduled Departure], [Scheduled Arrival],
                     Fare, Status, [Created At])
                OUTPUT INSERTED.[Trip Id]
                VALUES
                    (@Sched, @Route, @TripDate, @Dep, @Arr, @Fare, @Status, SYSDATETIMEOFFSET());",
                new
                {
                    Sched = req.ScheduleId,
                    Route = req.RouteId,
                    TripDate = tripDate,
                    Dep = dep,
                    Arr = arr,
                    Fare = req.Fare ?? route.BaseFare,
                    Status = status
                });

            return Ok(new { tripId = id });
        }
        catch (Exception ex) { return Fail(ex); }
    }

    [HttpGet("trips/records")]
    public async Task<IActionResult> TripRecords() => await GetTrips();

    [HttpPost("trips/{id:long}/depart")]
    public async Task<IActionResult> Depart(long id)
    {
        try
        {
            await using var conn = new SqlConnection(_connStr);
            var status = await DbHelpers.PickAllowed(conn, "Trips", "Status", null, "depart", "ongoing", "progress", "transit", "boarding");
            var rows = await conn.ExecuteAsync(@"
                UPDATE dbo.Trips
                SET [Actual Departure] = SYSDATETIMEOFFSET(),
                    Status = COALESCE(@Status, Status)
                WHERE [Trip Id] = @Id;", new { Id = id, Status = status });
            return rows == 0 ? NotFound() : NoContent();
        }
        catch (Exception ex) { return Fail(ex); }
    }

    [HttpPost("trips/{id:long}/arrive")]
    public async Task<IActionResult> Arrive(long id)
    {
        try
        {
            await using var conn = new SqlConnection(_connStr);
            var status = await DbHelpers.PickAllowed(conn, "Trips", "Status", null, "arriv", "complet");
            var rows = await conn.ExecuteAsync(@"
                UPDATE dbo.Trips
                SET [Actual Arrival] = SYSDATETIMEOFFSET(),
                    Status = COALESCE(@Status, Status)
                WHERE [Trip Id] = @Id;", new { Id = id, Status = status });
            return rows == 0 ? NotFound() : NoContent();
        }
        catch (Exception ex) { return Fail(ex); }
    }

    // ───────────── BUS ASSIGNMENTS (readable list + simple create) ─────────────
    [HttpGet("bus-assignments")]
    public async Task<IActionResult> GetBusAssignments()
    {
        try
        {
            await using var conn = new SqlConnection(_connStr);

            var cols = await DbHelpers.Columns(conn, "BusAssignments");
            var idCol = cols.FirstOrDefault(c => c.IsIdentity)?.ColumnName ?? cols[0].ColumnName;
            var rows = DbHelpers.ToCamel(
                await conn.QueryAsync($"SELECT * FROM dbo.BusAssignments ORDER BY [{idCol}] DESC;")).ToList();

            var trips = (await conn.QueryAsync<TripBrief>(@"
                SELECT t.[Trip Id] AS TripId, r.[Route Code] AS RouteCode, r.Origin AS Origin,
                       r.Destination AS Destination, t.[Scheduled Departure] AS Dep
                FROM dbo.Trips t JOIN dbo.Routes r ON r.[Route Id] = t.[Route Id];"))
                .ToDictionary(t => t.TripId,
                              t => $"{t.RouteCode} · {t.Origin} → {t.Destination} · {Fmt(t.Dep)}");

            var buses = (await OptionRows(conn, "Buses"))
                .Where(b => b["optionId"] is not null)
                .ToDictionary(b => Convert.ToInt64(b["optionId"]), b => b["label"]?.ToString() ?? "");

            var idKey = DbHelpers.Camel(idCol);
            var result = new List<Dictionary<string, object?>>();

            foreach (var r in rows)
            {
                var tripId = Get(r, "tripId");
                var busId = Get(r, "busId");

                var o = new Dictionary<string, object?>();
                o[idKey] = Get(r, idKey);                                   // id first (used by Delete)
                o["trip"] = tripId is not null && trips.TryGetValue(Convert.ToInt64(tripId), out var tl) ? tl : $"Trip #{tripId}";
                o["bus"] = busId is not null && buses.TryGetValue(Convert.ToInt64(busId), out var bl) ? bl : $"Bus #{busId}";
                foreach (var kv in r) if (!o.ContainsKey(kv.Key)) o[kv.Key] = kv.Value;
                result.Add(o);
            }

            return Ok(result);
        }
        catch (Exception ex) { return Fail(ex); }
    }

    [HttpPost("bus-assignments")]
    public async Task<IActionResult> AssignBus([FromBody] AssignBusRequest req)
    {
        var uid = DbHelpers.UserId(User);
        if (uid is null) return Unauthorized();
        if (req.TripId <= 0) return BadRequest(new { message = "Choose a trip." });
        if (req.BusId <= 0) return BadRequest(new { message = "Choose a bus." });

        try
        {
            await using var conn = new SqlConnection(_connStr);

            var tripOk = await conn.ExecuteScalarAsync<int>(
                "SELECT COUNT(1) FROM dbo.Trips WHERE [Trip Id] = @T;", new { T = req.TripId });
            if (tripOk == 0) return NotFound(new { message = "Trip not found." });

            var busCols = await DbHelpers.Columns(conn, "Buses");
            var busIdCol = busCols.FirstOrDefault(c => c.IsIdentity)?.ColumnName ?? busCols[0].ColumnName;
            var busOk = await conn.ExecuteScalarAsync<int>(
                $"SELECT COUNT(1) FROM dbo.Buses WHERE [{busIdCol}] = @B;", new { B = req.BusId });
            if (busOk == 0) return NotFound(new { message = "Bus not found." });

            var already = await conn.ExecuteScalarAsync<int>(
                "SELECT COUNT(1) FROM dbo.BusAssignments WHERE [Trip Id] = @T;", new { T = req.TripId });
            if (already > 0)
                return Conflict(new { message = "This trip already has a bus assigned. Delete the old assignment first." });

            var status = await DbHelpers.PickAllowed(conn, "BusAssignments", "Status", null, "assign", "active", "confirm")
                         ?? (await DbHelpers.AllowedValues(conn, "BusAssignments", "Status")).FirstOrDefault()
                         ?? "assigned";

            var id = await conn.ExecuteScalarAsync<long?>(@"
                INSERT INTO dbo.BusAssignments ([Trip Id], [Bus Id], [Assigned By User Id], [Assigned At], [Status])
                VALUES (@T, @B, @U, SYSDATETIMEOFFSET(), @S);
                SELECT CAST(SCOPE_IDENTITY() AS bigint);",
                new { T = req.TripId, B = req.BusId, U = uid, S = status });

            return Ok(new { id, tripId = req.TripId, busId = req.BusId, status });
        }
        catch (Exception ex) { return Fail(ex); }
    }

    // ───────────── GENERIC LIST / EDIT / DELETE (driver assignments, bus status) ─────────────
    [HttpGet("{resource}")]
    public async Task<IActionResult> List(string resource)
    {
        if (!Tables.TryGetValue(resource, out var table)) return NotFound();
        try
        {
            await using var conn = new SqlConnection(_connStr);
            return Ok(await TableCrud.List(conn, table));
        }
        catch (Exception ex) { return Fail(ex); }
    }

    [HttpGet("{resource}/schema")]
    public async Task<IActionResult> GetSchema(string resource)
    {
        if (!Tables.TryGetValue(resource, out var table)) return NotFound();
        try
        {
            await using var conn = new SqlConnection(_connStr);
            return Ok(await TableCrud.Schema(conn, table));
        }
        catch (Exception ex) { return Fail(ex); }
    }

    [HttpPost("{resource}")]
    public async Task<IActionResult> Create(string resource, [FromBody] JsonElement body)
    {
        if (!Tables.TryGetValue(resource, out var table) || IsBuses(resource)) return NotFound();
        try
        {
            await using var conn = new SqlConnection(_connStr);
            var id = await TableCrud.Insert(conn, table, body);
            return Ok(new { id });
        }
        catch (Exception ex) { return Fail(ex); }
    }

    [HttpPut("{resource}/{id:long}")]
    public async Task<IActionResult> Update(string resource, long id, [FromBody] JsonElement body)
    {
        if (!Tables.TryGetValue(resource, out var table)) return NotFound();
        try
        {
            await using var conn = new SqlConnection(_connStr);
            var rows = await TableCrud.Update(conn, table, id, body);
            return rows == 0 ? NotFound() : NoContent();
        }
        catch (Exception ex) { return Fail(ex); }
    }

    [HttpDelete("{resource}/{id:long}")]
    public async Task<IActionResult> Remove(string resource, long id)
    {
        if (!Tables.TryGetValue(resource, out var table) || IsBuses(resource)) return NotFound();
        try
        {
            await using var conn = new SqlConnection(_connStr);
            var rows = await TableCrud.Delete(conn, table, id);
            return rows == 0 ? NotFound() : NoContent();
        }
        catch (Exception ex) { return Fail(ex); }
    }
}