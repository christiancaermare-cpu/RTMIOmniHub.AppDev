using System.Security.Claims;
using System.Text.Json;
using Dapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using RTMIOmniHub.AppDev.WebAPI.DTOs;
using RTMIOmniHub.AppDev.WebAPI.Services;

namespace RTMIOmniHub.AppDev.WebAPI.Controllers;

public record SaveUserRequest(string? Username, string? MobileNumber, string? Password, int? RoleId, bool? IsActive);
public record SaveAnnouncementRequest(string? Title, string? Message, string? Category);

[Authorize(Roles = "Super Admin,SuperAdmin")]
[ApiController]
[Route("api/[controller]")]
public class SuperAdminController : ControllerBase
{
    private readonly string _connStr;
    private readonly PasswordHasherService _hasher;

    // URL name -> real table name
    private static readonly Dictionary<string, string> Tables = new(StringComparer.OrdinalIgnoreCase)
    {
        ["buses"] = "Buses",
        ["schedules"] = "Schedules",
        ["employees"] = "Employees",
        ["trips"] = "Trips"
    };

    public SuperAdminController(IConfiguration config, PasswordHasherService hasher)
    {
        _connStr = config.GetConnectionString("SystemDb")
            ?? throw new InvalidOperationException("Connection string 'SystemDb' is missing.");
        _hasher = hasher;
    }

    private static IEnumerable<Dictionary<string, object?>> ToCamel(IEnumerable<dynamic> rows) =>
        rows.Select(r => ((IDictionary<string, object>)r)
            .ToDictionary(k => char.ToLowerInvariant(k.Key[0]) + k.Key[1..], k => (object?)k.Value));

    private IActionResult Fail(Exception ex) => ex switch
    {
        SqlException { Number: 547 } => Conflict(new { message = "This record is used by other records, so it can't be removed. Deactivate it instead." }),
        SqlException sql => BadRequest(new { message = sql.Message }),
        _ => BadRequest(new { message = ex.Message })
    };

    // ───────────── ROUTES ─────────────
    [HttpGet("routes")]
    public async Task<IActionResult> GetRoutes()
    {
        await using var conn = new SqlConnection(_connStr);

        const string sql = @"
            SELECT [Route Id] AS RouteId, [Route Code] AS RouteCode, Origin, Destination,
                   [Distance Km] AS DistanceKm,
                   [Estimated Duration Minutes] AS EstimatedDurationMinutes,
                   [Base Fare] AS BaseFare, [Is Active] AS IsActive, [Created At] AS CreatedAt
            FROM dbo.Routes
            ORDER BY [Route Id] DESC;";

        return Ok(ToCamel(await conn.QueryAsync(sql)));
    }

    [HttpPost("routes")]
    public async Task<IActionResult> CreateRoute([FromBody] CreateRouteRequest req)
    {
        await using var conn = new SqlConnection(_connStr);

        const string sql = @"
            INSERT INTO dbo.Routes
                ([Route Code], Origin, Destination, [Distance Km],
                 [Estimated Duration Minutes], [Base Fare], [Is Active], [Created At])
            OUTPUT INSERTED.[Route Id]
            VALUES
                (@RouteCode, @Origin, @Destination, @DistanceKm,
                 @EstimatedDurationMinutes, @BaseFare, 1, SYSDATETIMEOFFSET());";

        var routeId = await conn.ExecuteScalarAsync<long>(sql, req);
        return Ok(new { routeId });
    }

    [HttpPut("routes/{id:long}")]
    public async Task<IActionResult> UpdateRoute(long id, [FromBody] CreateRouteRequest req)
    {
        await using var conn = new SqlConnection(_connStr);

        const string sql = @"
            UPDATE dbo.Routes
            SET [Route Code] = @RouteCode,
                Origin = @Origin,
                Destination = @Destination,
                [Distance Km] = @DistanceKm,
                [Estimated Duration Minutes] = @EstimatedDurationMinutes,
                [Base Fare] = @BaseFare
            WHERE [Route Id] = @Id;";

        var rows = await conn.ExecuteAsync(sql, new
        {
            Id = id,
            req.RouteCode,
            req.Origin,
            req.Destination,
            req.DistanceKm,
            req.EstimatedDurationMinutes,
            req.BaseFare
        });

        return rows == 0 ? NotFound() : NoContent();
    }

    [HttpDelete("routes/{id:long}")]
    public async Task<IActionResult> DeactivateRoute(long id)
    {
        await using var conn = new SqlConnection(_connStr);

        var rows = await conn.ExecuteAsync(
            "UPDATE dbo.Routes SET [Is Active] = 0 WHERE [Route Id] = @Id;", new { Id = id });

        return rows == 0 ? NotFound() : NoContent();
    }

    // ───────────── ANNOUNCEMENTS (simple: title, message, category) ─────────────
    [HttpGet("announcements")]
    public async Task<IActionResult> GetAnnouncements()
    {
        await using var conn = new SqlConnection(_connStr);

        const string sql = @"
            SELECT [Announcement Id] AS AnnouncementId, Title, Message, Category,
                   [Is Published] AS IsPublished, [Created At] AS CreatedAt
            FROM dbo.Announcements
            ORDER BY [Announcement Id] DESC;";

        return Ok(ToCamel(await conn.QueryAsync(sql)));
    }

    [HttpPost("announcements")]
    public async Task<IActionResult> CreateAnnouncement([FromBody] SaveAnnouncementRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Title) || string.IsNullOrWhiteSpace(req.Message))
            return BadRequest(new { message = "Title and message are required." });

        await using var conn = new SqlConnection(_connStr);

        // Who is posting? Read the user ID from the login token.
        var idText = User.FindFirst(ClaimTypes.NameIdentifier)?.Value
                     ?? User.FindFirst("sub")?.Value
                     ?? User.FindFirst("userId")?.Value;
        long? createdBy = long.TryParse(idText, out var uid) ? uid : null;

        const string sql = @"
            INSERT INTO dbo.Announcements
                ([Route Id], [Trip Id], [Created By User Id], Title, Message,
                 Category, [Starts At], [Expires At], [Is Published], [Created At])
            OUTPUT INSERTED.[Announcement Id]
            VALUES
                (NULL, NULL, @CreatedByUserId, @Title, @Message,
                 @Category, SYSDATETIMEOFFSET(), NULL, 1, SYSDATETIMEOFFSET());";

        var announcementId = await conn.ExecuteScalarAsync<long>(sql, new
        {
            CreatedByUserId = createdBy,
            req.Title,
            req.Message,
            Category = string.IsNullOrWhiteSpace(req.Category) ? "general" : req.Category
        });

        return Ok(new { announcementId });
    }

    // "Delete" hides the announcement from passengers; the record stays in the database.
    [HttpDelete("announcements/{id:long}")]
    public async Task<IActionResult> UnpublishAnnouncement(long id)
    {
        await using var conn = new SqlConnection(_connStr);
        var rows = await conn.ExecuteAsync(
            "UPDATE dbo.Announcements SET [Is Published] = 0 WHERE [Announcement Id] = @Id;", new { Id = id });
        return rows == 0 ? NotFound() : NoContent();
    }

    // ───────────── USERS (password is hashed, hash is never returned) ─────────────
    [HttpGet("users")]
    public async Task<IActionResult> GetUsers()
    {
        await using var conn = new SqlConnection(_connStr);

        const string sql = @"
            SELECT u.[User ID] AS UserId, u.Username, u.[Mobile Number] AS MobileNumber,
                   u.[Role ID] AS RoleId, r.[Role Name] AS RoleName,
                   u.[Is Active] AS IsActive, u.[Created At] AS CreatedAt
            FROM dbo.Users u
            LEFT JOIN dbo.Roles r ON r.[Role ID] = u.[Role ID]
            ORDER BY u.[User ID] DESC;";

        return Ok(ToCamel(await conn.QueryAsync(sql)));
    }

    [HttpPost("users")]
    public async Task<IActionResult> CreateUser([FromBody] SaveUserRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Username) || string.IsNullOrWhiteSpace(req.Password) || req.RoleId is null)
            return BadRequest(new { message = "Username, password and role ID are required." });

        await using var conn = new SqlConnection(_connStr);

        var exists = await conn.ExecuteScalarAsync<int>(
            "SELECT COUNT(1) FROM dbo.Users WHERE Username = @Username;", new { req.Username });
        if (exists > 0) return Conflict(new { message = "Username already exists." });

        const string sql = @"
            INSERT INTO dbo.Users (Username, [Mobile Number], [Password Hash], [Role ID], [Is Active], [Created At])
            OUTPUT INSERTED.[User ID]
            VALUES (@Username, @MobileNumber, @PasswordHash, @RoleId, 1, SYSDATETIMEOFFSET());";

        try
        {
            var userId = await conn.ExecuteScalarAsync<long>(sql, new
            {
                req.Username,
                req.MobileNumber,
                PasswordHash = _hasher.HashPassword(req.Password),
                req.RoleId
            });
            return Ok(new { userId });
        }
        catch (Exception ex) { return Fail(ex); }
    }

    [HttpPut("users/{id:long}")]
    public async Task<IActionResult> UpdateUser(long id, [FromBody] SaveUserRequest req)
    {
        await using var conn = new SqlConnection(_connStr);

        const string sql = @"
            UPDATE dbo.Users
            SET Username        = COALESCE(@Username, Username),
                [Mobile Number] = COALESCE(@MobileNumber, [Mobile Number]),
                [Role ID]       = COALESCE(@RoleId, [Role ID]),
                [Is Active]     = COALESCE(@IsActive, [Is Active]),
                [Password Hash] = COALESCE(@PasswordHash, [Password Hash])
            WHERE [User ID] = @Id;";

        try
        {
            var rows = await conn.ExecuteAsync(sql, new
            {
                Id = id,
                Username = string.IsNullOrWhiteSpace(req.Username) ? null : req.Username,
                MobileNumber = string.IsNullOrWhiteSpace(req.MobileNumber) ? null : req.MobileNumber,
                req.RoleId,
                req.IsActive,
                PasswordHash = string.IsNullOrWhiteSpace(req.Password) ? null : _hasher.HashPassword(req.Password)
            });
            return rows == 0 ? NotFound() : NoContent();
        }
        catch (Exception ex) { return Fail(ex); }
    }

    // "Delete" switches the account off so history stays intact.
    [HttpDelete("users/{id:long}")]
    public async Task<IActionResult> DeactivateUser(long id)
    {
        await using var conn = new SqlConnection(_connStr);
        var rows = await conn.ExecuteAsync(
            "UPDATE dbo.Users SET [Is Active] = 0 WHERE [User ID] = @Id;", new { Id = id });
        return rows == 0 ? NotFound() : NoContent();
    }

    // ───────────── BUSES, SCHEDULES, EMPLOYEES, TRIPS ─────────────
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
        if (!Tables.TryGetValue(resource, out var table)) return NotFound();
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
        if (!Tables.TryGetValue(resource, out var table)) return NotFound();
        try
        {
            await using var conn = new SqlConnection(_connStr);
            var rows = await TableCrud.Delete(conn, table, id);
            return rows == 0 ? NotFound() : NoContent();
        }
        catch (Exception ex) { return Fail(ex); }
    }
}