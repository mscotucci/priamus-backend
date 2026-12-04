using Microsoft.EntityFrameworkCore;
using Priamus.Trips.Operations.Application.Services;
using Priamus.Trips.Operations.Persistence;
using Priamus.Trips.Registry.Contracts;

namespace Priamus.Trips.Operations.Features.Statements;

/// <summary>
/// Reads the ended trips of a period, with their names, as the lines of a statement: what the Excel export
/// and the PDF statement are built on.
/// </summary>
internal sealed class StatementLinesHandler
{
    private readonly OperationsDbContext _db;
    private readonly ITripRegistry _registry;

    public StatementLinesHandler(OperationsDbContext db, ITripRegistry registry)
    {
        _db = db;
        _registry = registry;
    }

    /// <summary>
    /// Reads the ended trips whose day is in <paramref name="from"/> to <paramref name="to"/>, both included,
    /// of <paramref name="customerId"/> or of every customer when it is <c>null</c>, by trip day, then number,
    /// then id. Planned, in progress and deleted trips are never read. The names come from one call of the
    /// registry for vehicles, customers and locations and one for drivers.
    /// </summary>
    public async Task<IReadOnlyList<StatementLine>> HandleAsync(
        DateOnly from,
        DateOnly to,
        Guid? customerId,
        CancellationToken cancellationToken)
    {
        var trips = _db.Trips.AsNoTracking().WhereEndedBetween(from, to);
        if (customerId is { } customer)
        {
            trips = trips.Where(t => t.CustomerId == customer);
        }

        var ordered = await trips
            .OrderBy(t => t.Day)
            .ThenBy(t => t.Number)
            .ThenBy(t => t.Id)
            .ToListAsync(cancellationToken);

        var issueIds = (await trips.WhereOpenIssue(_db).Select(t => t.Id).ToListAsync(cancellationToken)).ToHashSet();

        var names = await _registry.DescribeAsync(
            [.. ordered.SelectMany(t => new[] { t.LeadingVehicleId, t.TrailerId }.OfType<Guid>()).Distinct()],
            [.. ordered.Select(t => t.CustomerId).Distinct()],
            [.. ordered.SelectMany(t => new[] { t.PickupLocationId, t.DeliveryLocationId }.OfType<Guid>()).Distinct()],
            cancellationToken);
        var drivers = await _registry.DescribeDriversAsync(
            [.. ordered.Select(t => t.DriverId).Distinct()], cancellationToken);

        return [.. ordered.Select(t =>
        {
            var pricing = t.Pricing!;
            return new StatementLine(
                t.Number,
                t.Day!.Value,
                names.CustomerOf(t.CustomerId),
                t.PickupLocationId is { } pickupId ? names.LocationOf(pickupId) : null,
                t.DeliveryLocationId is { } deliveryId ? names.LocationOf(deliveryId) : null,
                drivers.Single(d => d.Id == t.DriverId),
                names.Vehicles.Single(v => v.Id == t.LeadingVehicleId),
                t.TrailerId is { } trailerId ? names.Vehicles.Single(v => v.Id == trailerId) : null,
                t.MeasureKind!.Value,
                pricing.Quantity,
                pricing.UnitPrice,
                pricing.IsNightPriced,
                pricing.AppliedNightCallFee,
                pricing.MinimumApplied,
                pricing.MinimumKind,
                pricing.MinimumAmount,
                pricing.MinimumThreshold,
                pricing.Total,
                issueIds.Contains(t.Id));
        })];
    }
}
