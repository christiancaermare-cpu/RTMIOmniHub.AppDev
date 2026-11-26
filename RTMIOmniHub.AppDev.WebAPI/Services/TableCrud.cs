using System.Text.Json;
using Dapper;
using Microsoft.Data.SqlClient;

namespace RTMIOmniHub.AppDev.WebAPI.Services;

public class ColumnInfo
{
    public string Name { get; set; } = "";
    public string DataType { get; set; } = "";
    public int IsNullable { get; set; }
    public int? IsIdentity { get; set; }
    public int? IsComputed { get; set; }
}

// Reads a table's real columns from SQL Server, so it works with names like [Plate Number].
public static class TableCrud
{
    public static string Norm(string s) =>
        new string(s.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();

    // "Bus ID" -> "busId", "Plate Number" -> "plateNumber"
    public static string Camel(string column)
    {
        var parts = column.Split(new[] { ' ', '_' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.Length > 1 && p.All(char.IsUpper) ? p[0] + p[1..].ToLowerInvariant() : p);
        var s = string.Concat(parts);
        return s.Length == 0 ? column : char.ToLowerInvariant(s[0]) + s[1..];
    }

    public static string TypeFor(string dbType) => dbType switch
    {
        "bit" => "checkbox",
        "int" or "bigint" or "smallint" or "tinyint" or "decimal" or "numeric" or "float" or "real" or "money" => "number",
        "datetime" or "datetime2" or "datetimeoffset" or "smalldatetime" => "datetime",
        "date" => "date",
        _ => "text"
    };

    static bool IsAudit(ColumnInfo c) => Norm(c.Name) is "createdat" or "datecreated";

    public static async Task<List<ColumnInfo>> GetColumns(SqlConnection conn, string table)
    {
        const string sql = @"
            SELECT c.COLUMN_NAME AS Name,
                   c.DATA_TYPE AS DataType,
                   CASE WHEN c.IS_NULLABLE = 'YES' THEN 1 ELSE 0 END AS IsNullable,
                   COLUMNPROPERTY(OBJECT_ID('dbo.' + QUOTENAME(c.TABLE_NAME)), c.COLUMN_NAME, 'IsIdentity') AS IsIdentity,
                   COLUMNPROPERTY(OBJECT_ID('dbo.' + QUOTENAME(c.TABLE_NAME)), c.COLUMN_NAME, 'IsComputed') AS IsComputed
            FROM INFORMATION_SCHEMA.COLUMNS c
            WHERE c.TABLE_SCHEMA = 'dbo' AND c.TABLE_NAME = @Table
            ORDER BY c.ORDINAL_POSITION;";

        var cols = (await conn.QueryAsync<ColumnInfo>(sql, new { Table = table })).ToList();
        if (cols.Count == 0) throw new InvalidOperationException($"Table dbo.{table} was not found.");
        return cols;
    }

    static ColumnInfo IdColumn(List<ColumnInfo> cols) =>
        cols.FirstOrDefault(c => c.IsIdentity == 1) ?? cols.First();

    public static object? ToValue(JsonElement e)
    {
        switch (e.ValueKind)
        {
            case JsonValueKind.String:
                var s = e.GetString()?.Trim();
                return string.IsNullOrWhiteSpace(s) ? null : s;
            case JsonValueKind.Number:
                if (e.TryGetInt64(out var l)) return l;
                return e.GetDecimal();
            case JsonValueKind.True: return true;
            case JsonValueKind.False: return false;
            default: return null;
        }
    }

    public static async Task<List<Dictionary<string, object?>>> List(SqlConnection conn, string table)
    {
        var cols = await GetColumns(conn, table);
        var id = IdColumn(cols);
        var select = string.Join(", ", cols.Select(c => $"[{c.Name}]"));
        var rows = await conn.QueryAsync($"SELECT {select} FROM dbo.[{table}] ORDER BY [{id.Name}] DESC;");

        return rows
            .Select(r => ((IDictionary<string, object>)r)
                .ToDictionary(k => Camel(k.Key), k => (object?)k.Value))
            .ToList();
    }

    public static async Task<object> Schema(SqlConnection conn, string table)
    {
        var cols = await GetColumns(conn, table);
        return cols
            .Where(c => c.IsIdentity != 1 && c.IsComputed != 1 && !IsAudit(c))
            .Select(c => new { name = Camel(c.Name), type = TypeFor(c.DataType), nullable = c.IsNullable == 1 })
            .ToList();
    }

    public static async Task<long> Insert(SqlConnection conn, string table, JsonElement body)
    {
        var cols = await GetColumns(conn, table);
        var id = IdColumn(cols);
        var names = new List<string>();
        var values = new List<string>();
        var p = new DynamicParameters();
        var populated = new Dictionary<string, object?>();
        var i = 0;

        if (body.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in body.EnumerateObject())
            {
                var col = cols.FirstOrDefault(c => Norm(c.Name) == Norm(prop.Name));
                if (col is null || col.IsIdentity == 1 || col.IsComputed == 1 || IsAudit(col)) continue;

                var val = ToValue(prop.Value);
                if (val is null) continue;

                if (!populated.ContainsKey(col.Name))
                {
                    populated[col.Name] = val;
                    names.Add($"[{col.Name}]");
                    values.Add($"@p{i}");
                    p.Add($"p{i}", val);
                    i++;
                }
            }
        }

        // Fill required columns omitted by the form
        foreach (var col in cols.Where(c => c.IsIdentity != 1 && c.IsComputed != 1 && c.IsNullable == 0 && !populated.ContainsKey(c.Name)))
        {
            if (IsAudit(col) || col.DataType is "datetimeoffset" or "datetime2" or "datetime")
            {
                names.Add($"[{col.Name}]");
                values.Add("SYSDATETIMEOFFSET()");
                populated[col.Name] = DateTimeOffset.Now;
            }
            else if (col.DataType == "date")
            {
                names.Add($"[{col.Name}]");
                values.Add("CAST(GETDATE() AS date)");
                populated[col.Name] = DateTime.Today;
            }
            else if (col.DataType == "bit")
            {
                names.Add($"[{col.Name}]");
                values.Add("1");
                populated[col.Name] = true;
            }
            else if (Norm(col.Name) is "status" or "busstatus")
            {
                names.Add($"[{col.Name}]");
                values.Add($"@p{i}");
                p.Add($"p{i}", "Available");
                populated[col.Name] = "Available";
                i++;
            }
        }

        var missingRequired = cols
            .Where(c => c.IsIdentity != 1 && c.IsComputed != 1 && c.IsNullable == 0 && !populated.ContainsKey(c.Name))
            .Select(c => $"{c.Name} ({Camel(c.Name)})")
            .ToList();

        if (missingRequired.Count > 0)
        {
            throw new ArgumentException($"Missing required fields for dbo.{table}: {string.Join(", ", missingRequired)}");
        }

        if (names.Count == 0) throw new InvalidOperationException("No matching fields were sent.");

        var sql = $"INSERT INTO dbo.[{table}] ({string.Join(", ", names)}) OUTPUT INSERTED.[{id.Name}] VALUES ({string.Join(", ", values)});";
        return Convert.ToInt64(await conn.ExecuteScalarAsync<object>(sql, p));
    }
    public static async Task<int> Update(SqlConnection conn, string table, long id, JsonElement body)
    {
        var cols = await GetColumns(conn, table);
        var idCol = IdColumn(cols);
        var sets = new List<string>();
        var p = new DynamicParameters();
        var used = new HashSet<string>();
        var i = 0;

        if (body.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in body.EnumerateObject())
            {
                var col = cols.FirstOrDefault(c => Norm(c.Name) == Norm(prop.Name));
                if (col is null || col.Name == idCol.Name || col.IsIdentity == 1 || col.IsComputed == 1 || IsAudit(col) || !used.Add(col.Name)) continue;
                sets.Add($"[{col.Name}] = @p{i}");
                p.Add($"p{i}", ToValue(prop.Value));
                i++;
            }
        }

        if (sets.Count == 0) return 1;
        p.Add("id", id);
        return await conn.ExecuteAsync($"UPDATE dbo.[{table}] SET {string.Join(", ", sets)} WHERE [{idCol.Name}] = @id;", p);
    }

    public static async Task<int> Delete(SqlConnection conn, string table, long id)
    {
        var cols = await GetColumns(conn, table);
        var idCol = IdColumn(cols);
        return await conn.ExecuteAsync($"DELETE FROM dbo.[{table}] WHERE [{idCol.Name}] = @id;", new { id });
    }
}