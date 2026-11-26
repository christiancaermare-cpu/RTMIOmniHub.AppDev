using Dapper;
using Microsoft.AspNetCore.Authorization;   // NEW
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

        if (req.Password.Length < 8)   // NEW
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

    [Authorize(Roles = "SuperAdmin,Super Admin")]  // NEW: only a logged-in SuperAdmin can create staff
    [HttpPost("register-employee")]
    public async Task<IActionResult> RegisterEmployee([FromBody] RegisterEmployeeAdminRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Username) ||
            string.IsNullOrWhiteSpace(req.Password) ||
            string.IsNullOrWhiteSpace(req.EmployeeCode) ||
            string.IsNullOrWhiteSpace(req.FullName))
        {
            return BadRequest(new { message = "Username, password, employee code, and full name are required." });
        }

        if (req.Password.Length < 8)   // NEW
            return BadRequest(new { message = "Password must be at least 8 characters." });

        await using var conn = new SqlConnection(_connStr);

        var exists = await conn.ExecuteScalarAsync<int>(
            "SELECT COUNT(1) FROM dbo.Users WHERE Username = @Username;",
            new { req.Username });

        if (exists > 0)
            return Conflict(new { message = "Username already exists." });

        var roleName = await conn.QueryFirstOrDefaultAsync<string>(
            "SELECT [Role Name] FROM dbo.Roles WHERE [Role ID] = @RoleId;",
            new { req.RoleId });

        if (string.IsNullOrWhiteSpace(roleName))
            return BadRequest(new { message = "Invalid Role ID." });

        // NEW: passengers sign up on their own, not through this endpoint
        if (roleName.Equals("Passenger", StringComparison.OrdinalIgnoreCase))
            return BadRequest(new { message = "Use a staff role for employee accounts." });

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
                req.RoleId
            }, tx);

            const string insertEmpSql = @"
                INSERT INTO dbo.Employees
                    ([Employee Code], [User ID], [Full Name], [Employee Type], [Admin Level], [Assigned Terminal], [Employment Status], [Date Created])
                OUTPUT INSERTED.[Employee ID]
                VALUES
                    (@EmployeeCode, @UserId, @FullName, @EmployeeType, @AdminLevel, @AssignedTerminal, 'Active', SYSDATETIMEOFFSET());";

            var employeeId = await conn.ExecuteScalarAsync<long>(insertEmpSql, new
            {
                req.EmployeeCode,
                UserId = userId,
                req.FullName,
                req.EmployeeType,
                req.AdminLevel,
                req.AssignedTerminal
            }, tx);

            await tx.CommitAsync();

            // NEW: no token is returned, the admin stays logged in as themselves
            return Ok(new
            {
                userId,
                employeeId,
                username = req.Username,
                fullName = req.FullName,
                roleId = req.RoleId,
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

        if (!user.IsActive)   // NEW: was Forbid()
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