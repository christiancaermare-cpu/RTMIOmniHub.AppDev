using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

[ApiController]
[Route("api/trips")]
[Authorize(Roles = "Dispatcher")]
public class TripOperationsController : ControllerBase
{
    private readonly string _conn;

    public TripOperationsController(IConfiguration config) =>
        _conn = config.GetConnectionString("DefaultConnection")!; // check appsettings.json

    [HttpPatch("{id}/depart")]
    public Task<IActionResult> Depart(int id) => Run(
        @"UPDATE dbo.Trips SET ActualDeparture = GETDATE(), Status = 'departed'
          WHERE TripId = @id AND ActualDeparture IS NULL", id);

    [HttpPatch("{id}/arrive")]
    public Task<IActionResult> Arrive(int id) => Run(
        @"UPDATE dbo.Trips SET ActualArrival = GETDATE(), Status = 'arrived'
          WHERE TripId = @id AND ActualDeparture IS NOT NULL AND ActualArrival IS NULL", id);

    private async Task<IActionResult> Run(string sql, int id)
    {
        await using var con = new SqlConnection(_conn);
        await using var cmd = new SqlCommand(sql, con);
        cmd.Parameters.AddWithValue("@id", id);
        await con.OpenAsync();

        return await cmd.ExecuteNonQueryAsync() == 1
            ? Ok()
            : BadRequest("Trip not found or action not allowed.");
    }
}