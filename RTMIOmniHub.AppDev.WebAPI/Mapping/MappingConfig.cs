using Mapster;
using RTMIOmniHub.AppDev.WebAPI.DTOs;
using RTMIOmniHub.AppDev.WebAPI.Models;

namespace RTMIOmniHub.AppDev.WebAPI.Mapping;

public static class MappingConfig
{
    public static void Register(TypeAdapterConfig config)
    {
        // Same-named properties map by themselves. Only the differences are listed.
        config.NewConfig<TripRow, TripDto>()
            .Map(d => d.DepartureAt, s => s.ScheduledDeparture)
            .Map(d => d.ArrivalAt, s => s.ScheduledArrival)
            .Map(d => d.Label, s => s.RouteCode + " · " + s.Origin + " → " + s.Destination);
    }
}