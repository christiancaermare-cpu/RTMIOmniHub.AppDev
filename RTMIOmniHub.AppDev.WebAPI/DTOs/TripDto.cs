namespace RTMIOmniHub.AppDev.WebAPI.DTOs;

public class TripDto
{
    public long TripId { get; set; }
    public string RouteCode { get; set; } = "";
    public string Origin { get; set; } = "";
    public string Destination { get; set; } = "";
    public DateTimeOffset DepartureAt { get; set; }
    public DateTimeOffset? ArrivalAt { get; set; }
    public decimal Fare { get; set; }
    public string Status { get; set; } = "";
    public string Label { get; set; } = "";
}