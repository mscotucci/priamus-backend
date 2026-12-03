using Microsoft.EntityFrameworkCore;
using Priamus.Trips.Operations.Domain.Attachments;
using Priamus.Trips.Operations.Domain.Issues;
using Priamus.Trips.Operations.Domain.Trips;
using Priamus.Trips.Operations.Persistence;
using Priamus.Trips.Registry.Contracts;
using Priamus.Trips.SharedKernel.Results;
using Priamus.Trips.SharedKernel.Security;
using Priamus.Trips.SharedKernel.Time;

namespace Priamus.Trips.Operations.Features.ListMyTrips;

/// <summary>
/// Handles <c>GET /api/operations/driver/my-trips</c>: the driver's own ended trips of the last seven days,
/// and the older ones that are still open issues.
/// </summary>
internal sealed class ListMyTripsHandler
{
    private readonly OperationsDbContext _db;
    private readonly ITripRegistry _registry;
    private readonly IClock _clock;
    private readonly ICurrentUser _currentUser;

    public ListMyTripsHandler(
        OperationsDbContext db,
        ITripRegistry registry,
        IClock clock,
        ICurrentUser currentUser)
    {
        _db = db;
        _registry = registry;
        _clock = clock;
        _currentUser = currentUser;
    }

    /// <summary>
    /// Reads the session driver's ended trips whose day is today or one of the 6 days before (Italian day),
    /// the newest first by day then by start time (the one numbered last when both match), named by one
    /// registry read, each with the number of its required documents that have no attachment. It also reads the
    /// driver's ended trips before those seven days that are open issues, the oldest first (by day, then by
    /// number), each with the same number.
    /// </summary>
    public async Task<Result<MyTripsResponse>> HandleAsync(CancellationToken cancellationToken)
    {
        // The Driver policy requires the claim, so a handler reached without it is a wiring bug.
        var driverId = _currentUser.DriverId
            ?? throw new InvalidOperationException("The session names no driver.");

        var today = _clock.TodayInItaly();
        var from = Trip.FirstDayOfLastSevenDays(today);

        var trips = await _db.Trips.AsNoTracking()
            .Where(t => t.DriverId == driverId && t.End != null && t.Day >= from && t.Day <= today)
            .OrderByDescending(t => t.Day)
            .ThenByDescending(t => t.Start)
            .ThenByDescending(t => t.Number)
            .ToListAsync(cancellationToken);

        var older = await _db.Trips.AsNoTracking()
            .Where(t => t.DriverId == driverId && t.Day < from)
            .WhereOpenIssue(_db)
            .OrderBy(t => t.Day)
            .ThenBy(t => t.Number)
            .ToListAsync(cancellationToken);

        var listed = trips.Concat(older).ToList();
        var names = await _registry.DescribeAsync(
            [.. listed.SelectMany(t => new[] { t.LeadingVehicleId, t.TrailerId }.OfType<Guid>()).Distinct()],
            [.. listed.Select(t => t.CustomerId).Distinct()],
            [.. listed.SelectMany(t => new[] { t.PickupLocationId, t.DeliveryLocationId }.OfType<Guid>()).Distinct()],
            cancellationToken);

        // One read for the files of all the listed trips.
        var attached = await _db.AttachedDocumentsAsync([.. listed.Select(t => t.Id)], cancellationToken);

        MyTripDto ToMyTrip(Trip trip) => new(
            trip.ToDto(names),
            TripIssue.MissingDocuments(trip, attached.GetValueOrDefault(trip.Id) ?? new HashSet<TripDocument>()).Count);

        return new MyTripsResponse(today, [.. trips.Select(ToMyTrip)], [.. older.Select(ToMyTrip)]);
    }
}
