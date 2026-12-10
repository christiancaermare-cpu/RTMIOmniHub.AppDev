using System.Security.Claims;
using System.Text.Json;
using System.Text.RegularExpressions;
using Dapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using RTMIOmniHub.AppDev.WebAPI.Services;

namespace RTMIOmniHub.AppDev.WebAPI.Controllers;

public record SaveProfileRequest(string? Username, string? MobileNumber);

// Everything here only ever touches the signed-in passenger's own records.
// It shares the /api/Passenger prefix, so your existing "routes" action keeps working.
[Authorize(Roles = "Passenger")]
[ApiController]
[Route("api/Passenger")]
public class PassengerPortalController : ControllerBase
{
    private readonly string _connStr;

    // URL name -> (table, columns a passenger may fill in)
    private static readonly Dictionary<string, (string Table, string[] Allow)> Resources = new(StringComparer.OrdinalIgnoreCase)
    {
        ["support"] = ("SupportMessages", new[] { "subject", "message", "messagetype", "category", "details", "title", "body" }),
        ["feedback"] = ("Feedback", new[] { "tripid", "bookingid", "rating", "comment", "comments", "message", "feedback", "category" }),
        ["bookings"] = ("Bookings", new[] { "tripid", "seatnumber", "seatno", "seats", "seatcount", "numberofseats", "passengername" })
    };

    public PassengerPortalController(IConfiguration config)
    {
        _connStr = config.GetConnectionString("SystemDb")
            ?? throw new InvalidOperationException("Connection string 'SystemDb' is missing.");
    }

    private IActionResult Fail(Exception ex) => ex switch
    {
        SqlException { Number: 547 } sql => BadRequest(new { message = "That value isn't allowed: " + sql.Message }),
        SqlException sql => BadRequest(new { message = sql.Message }),
        _ => BadRequest(new { message = ex.Message })
    };

    // Who is signed in? Read the user ID from the login token (or look the user up by name).
    private async Task<(long Id, string Username)?> Me(SqlConnection conn)
    {
        var idText = User.FindFirst(ClaimTypes.NameIdentifier)?.Value
                     ?? User.FindFirst("sub")?.Value
                     ?? User.FindFirst("userId")?.Value
                     ?? User.FindFirst("uid")?.Value
                     ?? User.FindFirst("nameid")?.Value;
        var name = User.FindFirst(ClaimTypes.Name)?.Value
                   ?? User.FindFirst("unique_name")?.Value
                   ?? User.FindFirst("name")?.Value
                   ?? User.Identity?.Name;

        if (long.TryParse(idText, out var id))
        {
            var uname = name ?? await conn.ExecuteScalarAsync<string>(
                "SELECT Username FROM dbo.Users WHERE [User ID] = @id;", new { id }) ?? "";
            return (id, uname);
        }

        name ??= idText; // some tokens put the username in "sub"
        if (!string.IsNullOrWhiteSpace(name))
        {
            var found = await conn.QueryFirstOrDefaultAsync<long?>(
                "SELECT [User ID] FROM dbo.Users WHERE Username = @name;", new { name });
            if (found.HasValue) return (found.Value, name);
        }
        return null;
    }

    private async Task<IActionResult> ListTable(string table)
    {
        try
        {
            await using var conn = new SqlConnection(_connStr);
            var me = await Me(conn);
            if (me is null) return Unauthorized();
            return Ok(await PassengerData.ListMine(conn, table, me.Value.Id));
        }
        catch (Exception ex) { return Fail(ex); }
    }

    // ───────────── support, feedback, bookings ─────────────
    [HttpGet("{resource}")]
    public Task<IActionResult> List(string resource) =>
        Resources.TryGetValue(resource, out var r) ? ListTable(r.Table) : Task.FromResult<IActionResult>(NotFound());

    [HttpGet("{resource}/schema")]
    public async Task<IActionResult> GetSchema(string resource)
    {
        if (!Resources.TryGetValue(resource, out var r)) return NotFound();
        try
        {
            await using var conn = new SqlConnection(_connStr);
            return Ok(await PassengerData.Schema(conn, r.Table, r.Allow));
        }
        catch (Exception ex) { return Fail(ex); }
    }

    [HttpPost("{resource}")]
    public async Task<IActionResult> Create(string resource, [FromBody] JsonElement body)
    {
        if (!Resources.TryGetValue(resource, out var r)) return NotFound();
        try
        {
            await using var conn = new SqlConnection(_connStr);
            var me = await Me(conn);
            if (me is null) return Unauthorized();

            var defaults = new Dictionary<string, object?>
            {
                ["status"] = resource.Equals("support", StringComparison.OrdinalIgnoreCase) ? "Open" : "Pending",
                ["bookingstatus"] = "Pending",
                ["passengername"] = me.Value.Username
            };

            var id = await PassengerData.InsertMine(conn, r.Table, me.Value.Id, body, r.Allow, defaults);
            return Ok(new { id });
        }
        catch (Exception ex) { return Fail(ex); }
    }

    // ───────────── bookings extras ─────────────
    [HttpGet("bookings/history")]
    public Task<IActionResult> History() => ListTable("Bookings");

    [HttpPost("bookings/{id:long}/cancel")]
    public async Task<IActionResult> CancelBooking(long id)
    {
        try
        {
            await using var conn = new SqlConnection(_connStr);
            var me = await Me(conn);
            if (me is null) return Unauthorized();
            var rows = await PassengerData.CancelBooking(conn, id, me.Value.Id);
            return rows == 0 ? NotFound(new { message = "Booking not found." }) : NoContent();
        }
        catch (Exception ex) { return Fail(ex); }
    }

    // ───────────── tickets and payments (through the passenger's own bookings) ─────────────
    [HttpGet("tickets")]
    public Task<IActionResult> Tickets() => ListTable("Tickets");

    [HttpGet("payments")]
    public Task<IActionResult> Payments() => ListTable("Payments");

    [HttpGet("tickets/verify/{reference}")]
    public async Task<IActionResult> Verify(string reference)
    {
        try
        {
            await using var conn = new SqlConnection(_connStr);
            var t = await PassengerData.FindTicket(conn, reference.Trim());
            if (t is null) return NotFound(new { message = "No ticket found with that reference." });

            var status = t.Value.Status ?? "";
            var valid = !Regex.IsMatch(status, "cancel|used|expire|void|refund", RegexOptions.IgnoreCase);
            return Ok(new { isValid = valid, reference = t.Value.Reference, status = t.Value.Status });
        }
        catch (Exception ex) { return Fail(ex); }
    }

    // ───────────── profile ─────────────
    [HttpGet("profile")]
    public async Task<IActionResult> GetProfile()
    {
        try
        {
            await using var conn = new SqlConnection(_connStr);
            var me = await Me(conn);
            if (me is null) return Unauthorized();

            var row = await conn.QueryFirstOrDefaultAsync(
                "SELECT Username, [Mobile Number] AS MobileNumber FROM dbo.Users WHERE [User ID] = @id;",
                new { id = me.Value.Id });
            if (row == null) return NotFound();
            var d = (IDictionary<string, object>)row;
            return Ok(new { username = d["Username"], mobileNumber = d["MobileNumber"] });
        }
        catch (Exception ex) { return Fail(ex); }
    }

    [HttpPut("profile")]
    public async Task<IActionResult> UpdateProfile([FromBody] SaveProfileRequest req)
    {
        try
        {
            await using var conn = new SqlConnection(_connStr);
            var me = await Me(conn);
            if (me is null) return Unauthorized();

            if (!string.IsNullOrWhiteSpace(req.Username))
            {
                var taken = await conn.ExecuteScalarAsync<int>(
                    "SELECT COUNT(1) FROM dbo.Users WHERE Username = @u AND [User ID] <> @id;",
                    new { u = req.Username, id = me.Value.Id });
                if (taken > 0) return Conflict(new { message = "That username is already taken." });
            }

            await conn.ExecuteAsync(@"
                UPDATE dbo.Users
                SET Username        = COALESCE(@Username, Username),
                    [Mobile Number] = COALESCE(@Mobile, [Mobile Number])
                WHERE [User ID] = @id;",
                new
                {
                    id = me.Value.Id,
                    Username = string.IsNullOrWhiteSpace(req.Username) ? null : req.Username,
                    Mobile = string.IsNullOrWhiteSpace(req.MobileNumber) ? null : req.MobileNumber
                });

            return NoContent();
        }
        catch (Exception ex) { return Fail(ex); }
    }
}