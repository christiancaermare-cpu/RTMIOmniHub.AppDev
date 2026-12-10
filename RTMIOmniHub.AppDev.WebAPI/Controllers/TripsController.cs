using MapsterMapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RTMIOmniHub.AppDev.WebAPI.DTOs;
using RTMIOmniHub.AppDev.WebAPI.Repositories.Interfaces;

namespace RTMIOmniHub.AppDev.WebAPI.Controllers;

[Authorize]
[ApiController]
[Route("api/Trips")]
public class TripsController : ControllerBase
{
    private readonly ITripRepository _trips;
    private readonly IMapper _mapper;

    public TripsController(ITripRepository trips, IMapper mapper)
    {
        _trips = trips;
        _mapper = mapper;
    }

    [HttpGet("upcoming")]
    public async Task<IActionResult> Upcoming(CancellationToken ct)
    {
        var rows = await _trips.GetUpcomingAsync(ct);
        return Ok(_mapper.Map<List<TripDto>>(rows));
    }

    [HttpGet("{id:long}")]
    public async Task<IActionResult> GetById(long id, CancellationToken ct)
    {
        var row = await _trips.GetByIdAsync(id, ct);
        return row is null ? NotFound() : Ok(_mapper.Map<TripDto>(row));
    }
}