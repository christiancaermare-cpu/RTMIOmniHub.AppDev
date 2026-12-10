using System.Data;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Dapper;
using Microsoft.AspNetCore.Http;

namespace RTMIOmniHub.AppDev.WebAPI.Services;

public class ColInfo
{
    public string ColumnName { get; set; } = "";
    public string DataType { get; set; } = "";
    public bool IsNullable { get; set; }
    public bool IsIdentity { get; set; }
    public bool HasDefault { get; set; }
}

public static class DbHelpers
{
    // "Trip Id" -> tripId, "Scheduled Departure" -> scheduledDeparture
    public static string Camel(string key)
    {
        var parts = Regex.Split(key.Trim(), @"[\s_]+").Where(p => p.Length > 0).ToList();
        if (parts.Count == 0) return key;
        var sb = new StringBuilder();
        for (var i = 0; i < parts.Count; i++)
        {
            var p = parts[i];
            sb.Append(i == 0 ? char.ToLowerInvariant(p[0]) + p[1..] : char.ToUpperInvariant(p[0]) + p[1..]);
        }
        return sb.ToString();
    }

    public static IEnumerable<Dictionary<string, object?>> ToCamel(IEnumerable<dynamic> rows) =>
        rows.Select(r => ((IDictionary<string, object>)r)
            .ToDictionary(k => Camel(k.Key), k => (object?)k.Value));

    public static string Norm(string s) => Regex.Replace(s ?? "", "[^a-zA-Z0-9]", "").ToLowerInvariant();

    public static string Pretty(string s)
    {
        var t = s.Replace('_', ' ').Trim();
        return t.Length == 0 ? s : char.ToUpperInvariant(t[0]) + t[1..];
    }

    public static long? UserId(ClaimsPrincipal user)
    {
        var idText = user.FindFirst(ClaimTypes.NameIdentifier)?.Value
                     ?? user.FindFirst("sub")?.Value
                     ?? user.FindFirst("userId")?.Value;
        return long.TryParse(idText, out var id) ? id : null;
    }

    // Allowed values of a column, read from the table's CHECK constraint
    public static async Task<List<string>> AllowedValues(IDbConnection conn, string table, string column, IDbTransaction? tx = null)
    {
        var defs = await conn.QueryAsync<string>(
            "SELECT definition FROM sys.check_constraints WHERE parent_object_id = OBJECT_ID(@T);",
            new { T = "dbo." + table }, tx);

        return defs
            .Where(d => d.Contains("[" + column + "]", StringComparison.OrdinalIgnoreCase))
            .SelectMany(d => Regex.Matches(d, "'([^']*)'").Select(m => m.Groups[1].Value))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static async Task<string?> PickAllowed(IDbConnection conn, string table, string column, IDbTransaction? tx, params string[] keywords)
    {
        var allowed = await AllowedValues(conn, table, column, tx);
        return allowed.FirstOrDefault(v => keywords.Any(k => v.Contains(k, StringComparison.OrdinalIgnoreCase)));
    }

    public static async Task<List<ColInfo>> Columns(IDbConnection conn, string table, IDbTransaction? tx = null)
    {
        const string sql = @"
            SELECT c.name AS ColumnName, ty.name AS DataType,
                   c.is_nullable AS IsNullable, c.is_identity AS IsIdentity,
                   CAST(CASE WHEN c.default_object_id <> 0 THEN 1 ELSE 0 END AS bit) AS HasDefault
            FROM sys.columns c
            JOIN sys.types ty ON ty.user_type_id = c.user_type_id
            WHERE c.object_id = OBJECT_ID(@T) AND c.is_computed = 0 AND ty.name <> 'timestamp'
            ORDER BY c.column_id;";
        return (await conn.QueryAsync<ColInfo>(sql, new { T = "dbo." + table }, tx)).ToList();
    }

    private static readonly string[] UserColumnPriority =
        { "userid", "passengeruserid", "createdbyuserid", "senderuserid", "submittedbyuserid", "raisedbyuserid", "passengerid" };

    public static ColInfo? UserColumn(List<ColInfo> cols)
    {
        foreach (var name in UserColumnPriority)
        {
            var c = cols.FirstOrDefault(x => Norm(x.ColumnName) == name);
            if (c is not null) return c;
        }
        return null;
    }

    // Rows of a table that belong to the logged-in user (empty if the table has no user column)
    public static async Task<IEnumerable<Dictionary<string, object?>>> ListForUser(IDbConnection conn, string table, long uid)
    {
        var cols = await Columns(conn, table);
        var userCol = UserColumn(cols);
        if (userCol is null) return Enumerable.Empty<Dictionary<string, object?>>();

        var idCol = cols.FirstOrDefault(c => c.IsIdentity)?.ColumnName ?? cols[0].ColumnName;
        var rows = await conn.QueryAsync(
            $"SELECT * FROM dbo.[{table}] WHERE [{userCol.ColumnName}] = @Uid ORDER BY [{idCol}] DESC;", new { Uid = uid });
        return ToCamel(rows);
    }

    private static async Task<object?> ConvertValue(IDbConnection conn, string table, ColInfo c, JsonElement v)
    {
        object? val = v.ValueKind switch
        {
            JsonValueKind.Null or JsonValueKind.Undefined => null,
            JsonValueKind.String => string.IsNullOrWhiteSpace(v.GetString()) ? null : v.GetString()!.Trim(),
            JsonValueKind.Number => v.GetDecimal(),
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => v.ToString()
        };

        // text values must match the table's CHECK rule (any spelling is fixed automatically)
        if (val is string s)
        {
            var allowed = await AllowedValues(conn, table, c.ColumnName);
            if (allowed.Count > 0)
            {
                var match = allowed.FirstOrDefault(a => Norm(a) == Norm(s));
                if (match is null)
                    throw new ArgumentException($"{c.ColumnName} must be one of: {string.Join(", ", allowed)}.");
                val = match;
            }
        }
        return val;
    }

    // NEW: the table that a column points to (foreign key), or null if it has none
    public static async Task<string?> FkTable(IDbConnection conn, string table, string column)
    {
        return await conn.ExecuteScalarAsync<string?>(@"
            SELECT TOP 1 OBJECT_NAME(fkc.referenced_object_id)
            FROM sys.foreign_key_columns fkc
            WHERE fkc.parent_object_id = OBJECT_ID(@T)
              AND COL_NAME(fkc.parent_object_id, fkc.parent_column_id) = @C;",
            new { T = "dbo." + table, C = column });
    }

    // Inserts a row using the table's REAL columns. The logged-in user is filled in automatically
    // and required columns (dates, status, thread id, sender type...) get sensible values.
    public static async Task<long?> SmartInsert(IDbConnection conn, string table, JsonElement body, long uid, bool strict = true)   // CHANGED: strict option
    {
        var cols = await Columns(conn, table);
        var userCol = UserColumn(cols);

        var provided = new Dictionary<string, JsonProperty>();
        if (body.ValueKind == JsonValueKind.Object)
            foreach (var p in body.EnumerateObject()) provided[Norm(p.Name)] = p;

        if (strict)
        {
            var known = cols.Select(c => Norm(c.ColumnName)).ToHashSet();
            var unknown = provided.Where(kv => !known.Contains(kv.Key)).Select(kv => kv.Value.Name).ToList();
            if (unknown.Count > 0)
                throw new ArgumentException($"These fields don't exist in the {table} table: {string.Join(", ", unknown)}.");
        }

        var names = new List<string>();
        var values = new List<string>();
        var param = new DynamicParameters();
        var i = 0;

        foreach (var c in cols)
        {
            if (c.IsIdentity) continue;
            var key = Norm(c.ColumnName);
            string? expr = null;

            if (userCol is not null && c.ColumnName == userCol.ColumnName)
            {
                param.Add("p" + i, uid);
                expr = "@p" + i;
            }
            else if (provided.TryGetValue(key, out var prop))
            {
                param.Add("p" + i, await ConvertValue(conn, table, c, prop.Value));
                expr = "@p" + i;
            }
            else if (!c.IsNullable && !c.HasDefault)
            {
                if (key.EndsWith("threadid") || key.EndsWith("conversationid"))   // NEW
                {
                    // a message belongs to a thread: create the thread row if the table points to one,
                    // otherwise just use the next free number
                    var parent = await FkTable(conn, table, c.ColumnName);
                    long? threadId;
                    if (parent is not null)
                        threadId = await SmartInsert(conn, parent, body, uid, strict: false);
                    else
                        threadId = await conn.ExecuteScalarAsync<long>(
                            $"SELECT ISNULL(MAX([{c.ColumnName}]), 0) + 1 FROM dbo.[{table}];");

                    param.Add("p" + i, threadId);
                    expr = "@p" + i;
                }
                else if (c.DataType.Contains("date") || c.DataType.Contains("time")) expr = "SYSDATETIMEOFFSET()";
                else if (c.DataType == "bit") expr = "0";
                else
                {
                    // CHANGED: any other required text column (status, sender type...) gets an allowed value
                    var allowed = await AllowedValues(conn, table, c.ColumnName);
                    var prefs = new[] { "passenger", "customer", "user", "open", "new", "pending", "submit", "unread", "question" };

                    string? pick = null;
                    if (allowed.Count > 0)
                        pick = allowed.FirstOrDefault(v => prefs.Any(k => v.Contains(k, StringComparison.OrdinalIgnoreCase)))
                               ?? allowed[0];
                    else if (key.Contains("sendertype")) pick = "Passenger";
                    else if (key.Contains("status")) pick = "open";

                    if (pick is not null)
                    {
                        param.Add("p" + i, pick);
                        expr = "@p" + i;
                    }
                }
            }

            if (expr is null) continue;
            names.Add("[" + c.ColumnName + "]");
            values.Add(expr);
            i++;
        }

        if (names.Count == 0) throw new ArgumentException("Nothing to save.");

        var sql = $"INSERT INTO dbo.[{table}] ({string.Join(", ", names)}) VALUES ({string.Join(", ", values)}); SELECT CAST(SCOPE_IDENTITY() AS bigint);";
        return await conn.ExecuteScalarAsync<long?>(sql, param);
    }

    // Upcoming trips for the "choose a trip" dropdowns
    public static async Task<IEnumerable<Dictionary<string, object?>>> TripOptions(IDbConnection conn)
    {
        const string sql = @"
            SELECT t.[Trip Id] AS TripId, r.[Route Code] AS RouteCode, r.Origin, r.Destination,
                   t.[Scheduled Departure] AS ScheduledDeparture, t.Fare, t.Status
            FROM dbo.Trips t
            JOIN dbo.Routes r ON r.[Route Id] = t.[Route Id]
            WHERE t.[Scheduled Departure] >= DATEADD(HOUR, -12, SYSDATETIMEOFFSET())
            ORDER BY t.[Scheduled Departure];";
        return ToCamel(await conn.QueryAsync(sql));
    }

    public static string? FirstQueryValue(IQueryCollection q)
    {
        foreach (var kv in q)
        {
            var v = kv.Value.ToString();
            if (!string.IsNullOrWhiteSpace(v)) return v;
        }
        return null;
    }

    public static string? FirstBodyValue(JsonElement body)
    {
        if (body.ValueKind != JsonValueKind.Object) return null;
        foreach (var p in body.EnumerateObject())
            if (p.Value.ValueKind is JsonValueKind.String or JsonValueKind.Number)
            {
                var v = p.Value.ToString();
                if (!string.IsNullOrWhiteSpace(v)) return v;
            }
        return null;
    }

    public static async Task<object> VerifyTicket(IDbConnection conn, string? reference)
    {
        if (string.IsNullOrWhiteSpace(reference))
            return new { valid = false, message = "Enter a ticket number or booking reference." };

        var row = await conn.QueryFirstOrDefaultAsync(@"
            SELECT TOP 1 t.[Ticket Number] AS TicketNumber, b.[Booking Reference] AS BookingReference,
                   t.[Passenger Name] AS PassengerName, t.[Seat Number] AS SeatNumber, t.[Trip Id] AS TripId,
                   t.Status AS TicketStatus, b.Status AS BookingStatus
            FROM dbo.Tickets t
            JOIN dbo.Bookings b ON b.[Booking Id] = t.[Booking Id]
            WHERE t.[Ticket Number] = @Ref OR b.[Booking Reference] = @Ref;",
            new { Ref = reference.Trim() });

        if (row is null) return new { valid = false, message = "Ticket not found." };

        string ticketStatus = row.TicketStatus ?? "";
        string bookingStatus = row.BookingStatus ?? "";
        var bad = new[] { "cancel", "refund", "void", "expire" };
        var valid = !bad.Any(b => ticketStatus.Contains(b, StringComparison.OrdinalIgnoreCase)
                               || bookingStatus.Contains(b, StringComparison.OrdinalIgnoreCase));

        return new
        {
            valid,
            message = valid ? "Ticket is valid." : "Ticket is not valid (cancelled or refunded).",
            ticketNumber = (string)row.TicketNumber,
            bookingReference = (string)row.BookingReference,
            passengerName = (string)row.PassengerName,
            seatNumber = (string)row.SeatNumber,
            tripId = (long)row.TripId,
            status = ticketStatus,
            bookingStatus
        };
    }
}