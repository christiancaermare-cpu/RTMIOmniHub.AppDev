namespace RTMIOmniHub.AppDev.WebAPI.Models;

// One row of dbo.Trips joined with its route
public class TripRow
{
    public long TripId { get; set; }
    public string RouteCode { get; set; } = "";
    public string Origin { get; set; } = "";
    public string Destination { get; set; } = "";
    public DateTimeOffset ScheduledDeparture { get; set; }
    public DateTimeOffset? ScheduledArrival { get; set; }
    public decimal Fare { get; set; }
    public string Status { get; set; } = "";
}