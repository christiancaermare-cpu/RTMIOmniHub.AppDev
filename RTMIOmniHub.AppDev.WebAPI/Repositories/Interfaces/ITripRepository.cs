using RTMIOmniHub.AppDev.WebAPI.Models;

namespace RTMIOmniHub.AppDev.WebAPI.Repositories.Interfaces;

public interface ITripRepository
{
    // Trips that have not left yet, soonest first
    Task<IReadOnlyList<TripRow>> GetUpcomingAsync(CancellationToken ct = default);

    Task<TripRow?> GetByIdAsync(long tripId, CancellationToken ct = default);
}