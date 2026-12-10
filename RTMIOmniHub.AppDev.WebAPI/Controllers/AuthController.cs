using System.Text.RegularExpressions;
using Dapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using RTMIOmniHub.AppDev.WebAPI.DTOs;
using RTMIOmniHub.AppDev.WebAPI.Models;
using RTMIOmniHub.AppDev.WebAPI.Services;

namespace RTMIOmniHub.AppDev.WebAPI.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController : ControllerBase
{
    private readonly string _connStr;
    private readonly PasswordHasherService _hasher;
    private readonly JwtTokenService _jwt;

    // Account type -> word to look for in the Roles table (role IDs are looked up, never hard-coded)
    private static readonly Dictionary<string, (string RoleKeyword, string? AdminLevel)> StaffTypes =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["Dispatcher"] = ("dispatcher", "Dispatcher Admin"),
            ["Dispatcher Admin"] = ("dispatcher", "Dispatcher Admin"),
            ["Ticketing"] = ("ticket", "Ticketing Admin"),
            ["Ticketing Admin"] = ("ticket", "Ticketing Admin"),
            ["Passenger"] = ("passenger", null),
        };

    public AuthController(
        IConfiguration config,
        PasswordHasherService hasher,
        JwtTokenService jwt)
    {
        _connStr = config.GetConnectionString("SystemDb")
            ?? throw new InvalidOperationException("Connection string 'SystemDb' is missing.");
        _hasher = hasher;
        _jwt = jwt;
    }

    [HttpPost("register-passenger")]
    public async Task<IActionResult> RegisterPassenger([FromBody] RegisterPassengerRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Username) || string.IsNullOrWhiteSpace(req.Password))
            return BadRequest(new { message = "Username and password are required." });

        if (req.Password.Length < 8)
            return BadRequest(new { message = "Password must be at least 8 characters." });

        await using var conn = new SqlConnection(_connStr);

        var exists = await conn.ExecuteScalarAsync<int>(
            "SELECT COUNT(1) FROM dbo.Users WHERE Username = @Username;",
            new { req.Username });

        if (exists > 0)
            return Conflict(new { message = "Username already exists." });

        var passwordHash = _hasher.HashPassword(req.Password);

        const string sql = @"
            INSERT INTO dbo.Users
                (Username, [Mobile Number], [Password Hash], [Role ID], [Is Active], [Created At])
            OUTPUT INSERTED.[User ID]
            VALUES
                (@Username, @MobileNumber, @PasswordHash, 1, 1, SYSDATETIMEOFFSET());";

        var userId = await conn.ExecuteScalarAsync<long>(sql, new
        {
            req.Username,
            req.MobileNumber,
            PasswordHash = passwordHash
        });

        var token = _jwt.GenerateToken(userId, req.Username, "Passenger", 1);

        return Ok(new
        {
            userId,
            username = req.Username,
            roleId = 1,
            roleName = "Passenger",
            token
        });
    }

    [Authorize(Roles = "Super Admin,SuperAdmin")]
    [HttpPost("register-employee")]
    public async Task<IActionResult> RegisterEmployee([FromBody] RegisterEmployeeAdminRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Username) || string.IsNullOrWhiteSpace(req.Password))
            return BadRequest(new { message = "Username and password are required." });

        if (req.Password.Length < 8)
            return BadRequest(new { message = "Password must be at least 8 characters." });

        if (string.IsNullOrWhiteSpace(req.EmployeeType) ||
            !StaffTypes.TryGetValue(req.EmployeeType.Trim(), out var staff))
            return BadRequest(new { message = "Choose an account type." });

        var isPassenger = staff.RoleKeyword == "passenger";

        if (!isPassenger &&
            (string.IsNullOrWhiteSpace(req.EmployeeCode) || string.IsNullOrWhiteSpace(req.FullName)))
            return BadRequest(new { message = "Employee code and full name are required for staff accounts." });

        await using var conn = new SqlConnection(_connStr);

        var exists = await conn.ExecuteScalarAsync<int>(
            "SELECT COUNT(1) FROM dbo.Users WHERE Username = @Username;",
            new { req.Username });

        if (exists > 0)
            return Conflict(new { message = "Username already exists." });

        // Find the role by name in the Roles table
        var roles = (await conn.QueryAsync<(int RoleId, string RoleName)>(
            "SELECT [Role ID] AS RoleId, [Role Name] AS RoleName FROM dbo.Roles;")).ToList();

        var role = roles.FirstOrDefault(r =>
            Regex.Replace(r.RoleName ?? "", "[^a-zA-Z]", "")
                 .Contains(staff.RoleKeyword, StringComparison.OrdinalIgnoreCase));

        if (role.RoleName is null)
            return BadRequest(new { message = $"No role matching '{staff.RoleKeyword}' exists in the Roles table." });

        var roleId = role.RoleId;
        var roleName = role.RoleName;
        var passwordHash = _hasher.HashPassword(req.Password);

        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();

        try
        {
            const string insertUserSql = @"
                INSERT INTO dbo.Users
                    (Username, [Mobile Number], [Password Hash], [Role ID], [Is Active], [Created At])
                OUTPUT INSERTED.[User ID]
                VALUES
                    (@Username, @MobileNumber, @PasswordHash, @RoleId, 1, SYSDATETIMEOFFSET());";

            var userId = await conn.ExecuteScalarAsync<long>(insertUserSql, new
            {
                req.Username,
                req.MobileNumber,
                PasswordHash = passwordHash,
                RoleId = roleId
            }, tx);

            long? employeeId = null;

            // Passengers get a login only; staff also get an employee record
            if (!isPassenger)
            {
                const string insertEmpSql = @"
                    INSERT INTO dbo.Employees
                        ([Employee Code], [User ID], [Full Name], [Employee Type], [Admin Level], [Assigned Terminal], [Employment Status], [Date Created])
                    OUTPUT INSERTED.[Employee ID]
                    VALUES
                        (@EmployeeCode, @UserId, @FullName, @EmployeeType, @AdminLevel, @AssignedTerminal, 'Active', SYSDATETIMEOFFSET());";

                employeeId = await conn.ExecuteScalarAsync<long>(insertEmpSql, new
                {
                    req.EmployeeCode,
                    UserId = userId,
                    req.FullName,
                    EmployeeType = req.EmployeeType.Trim(),
                    AdminLevel = staff.AdminLevel,
                    req.AssignedTerminal
                }, tx);
            }

            await tx.CommitAsync();

            return Ok(new
            {
                userId,
                employeeId,
                username = req.Username,
                fullName = req.FullName,
                roleId,
                roleName
            });
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Username) || string.IsNullOrWhiteSpace(req.Password))
            return BadRequest(new { message = "Username and password are required." });

        await using var conn = new SqlConnection(_connStr);

        const string sql = @"
            SELECT TOP 1
                u.[User ID]       AS UserId,
                u.Username        AS Username,
                u.[Mobile Number] AS MobileNumber,
                u.[Password Hash] AS PasswordHash,
                u.[Role ID]       AS RoleId,
                r.[Role Name]     AS RoleName,
                u.[Is Active]     AS IsActive,
                u.[Created At]    AS CreatedAt
            FROM dbo.Users u
            INNER JOIN dbo.Roles r ON u.[Role ID] = r.[Role ID]
            WHERE u.Username = @Username;";

        var user = await conn.QueryFirstOrDefaultAsync<UserRecord>(sql, new { req.Username });

        if (user is null || !_hasher.VerifyPassword(req.Password, user.PasswordHash))
            return Unauthorized(new { message = "Invalid username or password." });

        if (!user.IsActive)
            return StatusCode(403, new { message = "This account is deactivated." });

        var token = _jwt.GenerateToken(user.UserId, user.Username, user.RoleName, user.RoleId);

        return Ok(new
        {
            userId = user.UserId,
            username = user.Username,
            mobileNumber = user.MobileNumber,
            roleId = user.RoleId,
            roleName = user.RoleName,
            token
        });
    }
}