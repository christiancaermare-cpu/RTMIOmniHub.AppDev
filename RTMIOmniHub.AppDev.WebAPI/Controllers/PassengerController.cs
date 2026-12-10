using System.Text.Json;
using Dapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using RTMIOmniHub.AppDev.WebAPI.Services;

namespace RTMIOmniHub.AppDev.WebAPI.Controllers;

[Authorize]
[ApiController]
[Route("api/Passenger")]
public class PassengerExtrasController : ControllerBase
{
    private readonly string _connStr;

    public PassengerExtrasController(IConfiguration config)
    {
        _connStr = config.GetConnectionString("SystemDb")
            ?? throw new InvalidOperationException("Connection string 'SystemDb' is missing.");
    }

    private async Task<IActionResult> Save(string table, JsonElement body)
    {
        var uid = DbHelpers.UserId(User);
        if (uid is null) return Unauthorized();
        try
        {
            await using var conn = new SqlConnection(_connStr);
            var id = await DbHelpers.SmartInsert(conn, table, body, uid.Value);
            return Ok(new { id });
        }
        catch (ArgumentException ex) { return BadRequest(new { message = ex.Message }); }
        catch (SqlException ex) { return BadRequest(new { message = ex.Message }); }
    }

    private async Task<IActionResult> Mine(string table)
    {
        var uid = DbHelpers.UserId(User);
        if (uid is null) return Unauthorized();
        await using var conn = new SqlConnection(_connStr);
        return Ok(await DbHelpers.ListForUser(conn, table, uid.Value));
    }

    // ───────────── Matches the form's field names to the table's REAL column names ─────────────
    // The form sends names like "messageType" and "message". If the table calls them something else
    // (Category, Message Body ...), they are renamed here before saving.
    private static readonly Dictionary<string, string[]> SupportAliases = new()
    {
        ["messagetype"] = new[] { "category", "type", "supporttype", "concerntype", "issuetype", "topic", "reason" },
        ["message"] = new[] { "messagebody", "body", "content", "details", "description", "messagetext", "text", "concern", "remarks", "comment", "comments" },
        ["subject"] = new[] { "title", "topic", "heading" },
    };

    // Fields that are simply left out when the table has no matching column
    private static readonly HashSet<string> OptionalFields = new() { "messagetype" };

    private static async Task<JsonElement> AlignToColumns(
        SqlConnection conn, string table, JsonElement body, Dictionary<string, string[]> aliases)
    {
        var cols = (await DbHelpers.Columns(conn, table)).ToList();
        var result = new Dictionary<string, JsonElement>();
        var missing = new List<string>();

        if (body.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in body.EnumerateObject())
            {
                var n = DbHelpers.Norm(prop.Name);

                // 1. exact match (ignoring spaces and capital letters)
                var col = cols.FirstOrDefault(c => DbHelpers.Norm(c.ColumnName) == n);

                // 2. a known alternative name
                if (col is null && aliases.TryGetValue(n, out var alternatives))
                    col = alternatives
                        .Select(a => cols.FirstOrDefault(c => DbHelpers.Norm(c.ColumnName) == a))
                        .FirstOrDefault(c => c is not null);

                if (col is null)
                {
                    if (!OptionalFields.Contains(n)) missing.Add(prop.Name);
                    continue;
                }
                result[col.ColumnName] = prop.Value.Clone();
            }
        }

        if (missing.Count > 0)
            throw new ArgumentException(
                $"These fields don't match the {table} table: {string.Join(", ", missing)}. " +
                $"Its columns are: {string.Join(", ", cols.Select(c => c.ColumnName))}.");

        return JsonSerializer.SerializeToElement(result);
    }

    // ───────────── FEEDBACK ─────────────
    [HttpGet("feedback")]
    public Task<IActionResult> GetFeedback() => Mine("Feedback");

    [HttpPost("feedback")]
    public Task<IActionResult> PostFeedback([FromBody] JsonElement body) => Save("Feedback", body);

    // ───────────── SUPPORT ─────────────
    [HttpGet("support")]
    public Task<IActionResult> GetSupport() => Mine("SupportMessages");

    [HttpPost("support")]
    public async Task<IActionResult> PostSupport([FromBody] JsonElement body)
    {
        try
        {
            await using var conn = new SqlConnection(_connStr);
            var aligned = await AlignToColumns(conn, "SupportMessages", body, SupportAliases);
            return await Save("SupportMessages", aligned);
        }
        catch (ArgumentException ex) { return BadRequest(new { message = ex.Message }); }
        catch (SqlException ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpGet("support/types")]
    public async Task<IActionResult> SupportTypes()
    {
        await using var conn = new SqlConnection(_connStr);
        var cols = await DbHelpers.Columns(conn, "SupportMessages");
        var typeCol = cols.FirstOrDefault(c =>
            new[] { "messagetype", "type", "category", "supporttype", "concerntype" }.Contains(DbHelpers.Norm(c.ColumnName)));

        var allowed = typeCol is null
            ? new List<string>()
            : await DbHelpers.AllowedValues(conn, "SupportMessages", typeCol.ColumnName);
        if (allowed.Count == 0) allowed = new List<string> { "Question", "Concern", "Complaint" };

        return Ok(allowed.Select(a => new { value = a, label = DbHelpers.Pretty(a) }));
    }

    // ───────────── TRIP DROPDOWN + VERIFY ─────────────
    [HttpGet("trip-options")]
    public async Task<IActionResult> TripOptions()
    {
        await using var conn = new SqlConnection(_connStr);
        return Ok(await DbHelpers.TripOptions(conn));
    }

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
}

// Passenger "Announcements" page calls /api/Announcements/active
[Authorize]
[ApiController]
[Route("api/Announcements")]
public class AnnouncementsController : ControllerBase
{
    private readonly string _connStr;

    public AnnouncementsController(IConfiguration config)
    {
        _connStr = config.GetConnectionString("SystemDb")
            ?? throw new InvalidOperationException("Connection string 'SystemDb' is missing.");
    }

    [HttpGet("active")]
    public async Task<IActionResult> Active()
    {
        await using var conn = new SqlConnection(_connStr);
        const string sql = @"
            SELECT [Announcement Id] AS AnnouncementId, Title, Message, Category,
                   [Starts At] AS StartsAt, [Expires At] AS ExpiresAt, [Created At] AS CreatedAt
            FROM dbo.Announcements
            WHERE [Is Published] = 1
              AND ([Starts At] IS NULL OR [Starts At] <= SYSDATETIMEOFFSET())
              AND ([Expires At] IS NULL OR [Expires At] > SYSDATETIMEOFFSET())
            ORDER BY [Announcement Id] DESC;";
        return Ok(DbHelpers.ToCamel(await conn.QueryAsync(sql)));
    }
}