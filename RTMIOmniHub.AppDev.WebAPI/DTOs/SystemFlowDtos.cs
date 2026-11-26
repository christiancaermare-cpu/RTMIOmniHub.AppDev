namespace RTMIOmniHub.AppDev.WebAPI.DTOs;

public record RegisterPassengerRequest(
    string Username,
    string Password,
    string? MobileNumber
);

public record RegisterEmployeeAdminRequest(
    string Username,
    string Password,
    string? MobileNumber,
    int RoleId,
    string EmployeeCode,
    string FullName,
    string? EmployeeType,
    string? AdminLevel,
    string? AssignedTerminal
);

public record LoginRequest(
    string Username,
    string Password
);

public record AssignBusRequest(
    long TripId,
    long BusId,
    long? AssignedByUserId
);

public record AssignDriverRequest(
    long TripId,
    long EmployeeId,
    string? AssignmentRole
);

public record UpdateTripTimesRequest(
    DateTimeOffset? ActualDeparture,
    DateTimeOffset? ActualArrival,
    string? Status
);

public record CreateBookingRequest(
    long TripId,
    long? UserId,
    long? CreatedByUserId,
    string PassengerName,
    string? PassengerEmail,
    string? PassengerPhone,
    int SeatCount,
    List<string>? SeatNumbers
);

public record RecordPaymentRequest(
    long BookingId,
    long? RecordedByUserId,
    decimal Amount,
    string PaymentMethod,
    string? ProviderTransactionRef
);

public record CreateRouteRequest(
    string RouteCode,
    string Origin,
    string Destination,
    decimal? DistanceKm,
    int? EstimatedDurationMinutes,
    decimal BaseFare
);

public record CreateAnnouncementRequest(
    long? RouteId,
    long? TripId,
    long? CreatedByUserId,
    string Title,
    string Message,
    string? Category,
    DateTimeOffset? ExpiresAt
);
public class CreateStaffDto
{
    public string FullName { get; set; } = "";
    public string Username { get; set; } = "";
    public string Password { get; set; } = "";
    public string Role { get; set; } = "";   // Ticketing, Dispatcher, SuperAdmin
}


