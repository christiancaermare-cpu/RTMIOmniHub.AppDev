using System.Text.Json;
using Dapper;
using Microsoft.Data.SqlClient;

namespace RTMIOmniHub.AppDev.WebAPI.Services;

// Passenger-scoped data access. Reads each table's real columns at run time,
// so it works with names like [Booking Reference] without hard-coding them.
public static class PassengerData
{
    static readonly string[] UserKeys = { "userid", "createdbyuserid", "passengerid", "customerid" };

    static ColumnInfo? Find(List<ColumnInfo> cols, params string[] norms) =>
        cols.FirstOrDefault(c => norms.Contains(TableCrud.Norm(c.Name)));

    static ColumnInfo? OwnerColumn(List<ColumnInfo> cols) =>
        Find(cols, "userid") ?? Find(cols, "passengerid") ?? Find(cols, "createdbyuserid") ?? Find(cols, "customerid");

    static bool IsDate(ColumnInfo c) => c.DataType is "datetimeoffset" or "datetime2" or "datetime" or "smalldatetime";

    // Columns the server fills in: ids, timestamps, the owner, generated references.
    static bool IsSystem(ColumnInfo c)
    {
        var n = TableCrud.Norm(c.Name);
        return c.IsIdentity == 1 || c.IsComputed == 1
            || UserKeys.Contains(n)
            || n is "createdat" or "datecreated" or "updatedat" or "modifiedat"
            || n.Contains("reference") || n.Contains("thread");
    }

    // Columns a passenger may type into.
    static List<ColumnInfo> Editable(List<ColumnInfo> cols, string[]? allow)
    {
        var candidates = cols.Where(c => !IsSystem(c)).ToList();
        if (allow != null)
        {
            var picked = candidates.Where(c => allow.Contains(TableCrud.Norm(c.Name))).ToList();
            if (picked.Count > 0) return picked;
        }
        return candidates
            .Where(c => c.DataType != "bit" && !IsDate(c) && !TableCrud.Norm(c.Name).Contains("status"))
            .ToList();
    }

    static Dictionary<string, object?> ToCamelRow(object row) =>
        ((IDictionary<string, object>)row).ToDictionary(k => TableCrud.Camel(k.Key), k => (object?)k.Value);

    public static async Task<object> Schema(SqlConnection conn, string table, string[]? allow)
    {
        var cols = await TableCrud.GetColumns(conn, table);
        return Editable(cols, allow)
            .Select(c => new { name = TableCrud.Camel(c.Name), type = TableCrud.TypeFor(c.DataType), nullable = c.IsNullable == 1 })
            .ToList();
    }

    // Only the signed-in passenger's own rows.
    public static async Task<List<Dictionary<string, object?>>> ListMine(SqlConnection conn, string table, long userId)
    {
        var cols = await TableCrud.GetColumns(conn, table);
        var idCol = cols.FirstOrDefault(c => c.IsIdentity == 1) ?? cols.First();
        var select = string.Join(", ", cols.Select(c => $"[{c.Name}]"));
        string where;

        var owner = OwnerColumn(cols);
        if (owner != null)
        {
            where = $"[{owner.Name}] = @uid";
        }
        else
        {
            // e.g. Tickets / Payments belong to a booking, and the booking belongs to the user
            var bookingRef = Find(cols, "bookingid")
                ?? throw new InvalidOperationException($"dbo.{table} has no user or booking column to filter by.");
            var bCols = await TableCrud.GetColumns(conn, "Bookings");
            var bId = Find(bCols, "bookingid") ?? throw new InvalidOperationException("dbo.Bookings has no Booking Id column.");
            var bOwner = OwnerColumn(bCols) ?? throw new InvalidOperationException("dbo.Bookings has no user column.");
            where = $"[{bookingRef.Name}] IN (SELECT [{bId.Name}] FROM dbo.[Bookings] WHERE [{bOwner.Name}] = @uid)";
        }

        var rows = await conn.QueryAsync(
            $"SELECT {select} FROM dbo.[{table}] WHERE {where} ORDER BY [{idCol.Name}] DESC;", new { uid = userId });
        return rows.Select(r => ToCamelRow((object)r)).ToList();
    }

    public static async Task<long> InsertMine(SqlConnection conn, string table, long userId, JsonElement body,
        string[]? allow, Dictionary<string, object?> defaults)
    {
        var cols = await TableCrud.GetColumns(conn, table);
        var idCol = cols.FirstOrDefault(c => c.IsIdentity == 1) ?? cols.First();
        var editable = Editable(cols, allow);

        var names = new List<string>();
        var values = new List<string>();
        var p = new DynamicParameters();
        var used = new HashSet<string>();
        var i = 0;

        void AddParam(ColumnInfo col, object? val)
        {
            names.Add($"[{col.Name}]"); values.Add($"@p{i}"); p.Add($"p{i}", val); used.Add(col.Name); i++;
        }
        void AddRaw(ColumnInfo col, string sql)
        {
            names.Add($"[{col.Name}]"); values.Add(sql); used.Add(col.Name);
        }

        // 1. what the passenger typed (only allowed columns)
        if (body.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in body.EnumerateObject())
            {
                var match = editable.FirstOrDefault(c => TableCrud.Norm(c.Name) == TableCrud.Norm(prop.Name));
                if (match == null || used.Contains(match.Name)) continue;
                var val = TableCrud.ToValue(prop.Value);
                if (val == null) continue;
                AddParam(match, val);
            }
        }

        // 2. the signed-in user owns the record
        foreach (var owner in cols.Where(c => UserKeys.Contains(TableCrud.Norm(c.Name)) && !used.Contains(c.Name)))
            AddParam(owner, userId);

        // 3. generated references and sensible defaults
        foreach (var c in cols.Where(c => c.IsIdentity != 1 && c.IsComputed != 1 && !used.Contains(c.Name)))
        {
            var n = TableCrud.Norm(c.Name);
            if (n.Contains("reference") || n.Contains("thread"))
                AddParam(c, "RT" + DateTime.UtcNow.ToString("yyMMdd") + "-" + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant());
            else if (defaults.TryGetValue(n, out var dv))
                AddParam(c, dv);
        }

        // 4. required timestamps and flags
        foreach (var c in cols.Where(c => c.IsIdentity != 1 && c.IsComputed != 1 && c.IsNullable == 0 && !used.Contains(c.Name)))
        {
            if (IsDate(c)) AddRaw(c, "SYSDATETIMEOFFSET()");
            else if (c.DataType == "bit")
            {
                var n = TableCrud.Norm(c.Name);
                AddRaw(c, n.Contains("active") || n.Contains("publish") || n.Contains("visible") ? "1" : "0");
            }
        }

        if (names.Count == 0) throw new InvalidOperationException("Nothing to save.");

        var sql = $"INSERT INTO dbo.[{table}] ({string.Join(", ", names)}) OUTPUT INSERTED.[{idCol.Name}] VALUES ({string.Join(", ", values)});";
        return Convert.ToInt64(await conn.ExecuteScalarAsync<object>(sql, p));
    }

    public static async Task<int> CancelBooking(SqlConnection conn, long bookingId, long userId)
    {
        var cols = await TableCrud.GetColumns(conn, "Bookings");
        var id = Find(cols, "bookingid") ?? throw new InvalidOperationException("dbo.Bookings has no Booking Id column.");
        var status = Find(cols, "bookingstatus", "status") ?? throw new InvalidOperationException("dbo.Bookings has no status column.");
        var owner = OwnerColumn(cols) ?? throw new InvalidOperationException("dbo.Bookings has no user column.");

        return await conn.ExecuteAsync(
            $"UPDATE dbo.[Bookings] SET [{status.Name}] = 'Cancelled' WHERE [{id.Name}] = @id AND [{owner.Name}] = @uid;",
            new { id = bookingId, uid = userId });
    }

    // Returns only the reference and status, never other people's details.
    public static async Task<(string? Reference, string? Status)?> FindTicket(SqlConnection conn, string reference)
    {
        var cols = await TableCrud.GetColumns(conn, "Tickets");
        var refCol = cols.FirstOrDefault(c => TableCrud.Norm(c.Name).Contains("reference"))
            ?? cols.FirstOrDefault(c => TableCrud.Norm(c.Name).Contains("code"))
            ?? cols.FirstOrDefault(c => TableCrud.Norm(c.Name).Contains("number"))
            ?? throw new InvalidOperationException("dbo.Tickets has no reference column.");
        var statusCol = cols.FirstOrDefault(c => TableCrud.Norm(c.Name).Contains("status"));

        var statusSql = statusCol != null ? $"CAST([{statusCol.Name}] AS nvarchar(100))" : "CAST(NULL AS nvarchar(100))";
        var row = await conn.QueryFirstOrDefaultAsync(
            $"SELECT TOP 1 CAST([{refCol.Name}] AS nvarchar(100)) AS Reference, {statusSql} AS Status FROM dbo.[Tickets] WHERE [{refCol.Name}] = @r;",
            new { r = reference });

        if (row == null) return null;
        var d = (IDictionary<string, object>)row;
        return (d["Reference"] as string, d["Status"] as string);
    }
}