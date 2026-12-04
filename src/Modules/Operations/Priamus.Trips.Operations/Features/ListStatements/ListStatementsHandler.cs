using Microsoft.EntityFrameworkCore;
using Priamus.Trips.Operations.Application.Services;
using Priamus.Trips.Operations.Persistence;
using Priamus.Trips.Registry.Contracts;
using Priamus.Trips.SharedKernel.Results;
using TripMeasureKind = Priamus.Trips.Operations.Domain.Trips.TripMeasureKind;

namespace Priamus.Trips.Operations.Features.ListStatements;

/// <summary>
/// Handles <c>GET /api/operations/backoffice/statements</c>: the ended trips whose day is in the period,
/// summed per customer in SQL, with the figures and totals of the whole period.
/// </summary>
internal sealed class ListStatementsHandler
{
    private readonly OperationsDbContext _db;
    private readonly ITripRegistry _registry;

    public ListStatementsHandler(OperationsDbContext db, ITripRegistry registry)
    {
        _db = db;
        _registry = registry;
    }

    /// <summary>
    /// Sums the ended trips of the period per customer: trips, the amount of each pricing mode (<c>null</c>
    /// when the customer has no trip of that mode), the trips priced at the night price and their amount, the
    /// total amount and the open issues. Planned, in progress and deleted trips are never counted. Rows come
    /// by amount, highest first, then company name, then customer id. A period with no ended trip has no rows,
    /// no figures and no totals, and no open issues.
    /// </summary>
    public async Task<Result<StatementsResponse>> HandleAsync(
        ListStatementsRequest request,
        CancellationToken cancellationToken)
    {
        var from = request.From!.Value;
        var to = request.To!.Value;
        var trips = _db.Trips.AsNoTracking().WhereEndedBetween(from, to);

        // The night conditions repeat TripPricing.IsNightPriced, which EF cannot translate.
        // One group per customer and pricing mode, summed in SQL: a mode with no trip has no group, so its amount
        // stays null (a conditional sum over no trip would come back as zero).
        var groups = await trips
            .GroupBy(t => new { t.CustomerId, t.MeasureKind })
            .Select(g => new
            {
                g.Key.CustomerId,
                g.Key.MeasureKind,
                Trips = g.Count(),
                NightTrips = g.Count(t => t.Pricing!.IsNight && t.Pricing.NightSurcharge),
                NightAmount = g.Sum(t => t.Pricing!.IsNight && t.Pricing.NightSurcharge ? t.Pricing.Total : 0m),
                Amount = g.Sum(t => t.Pricing!.Total),
            })
            .ToListAsync(cancellationToken);

        var sums = groups
            .GroupBy(g => g.CustomerId)
            .Select(c => new
            {
                CustomerId = c.Key,
                Trips = c.Sum(g => g.Trips),
                ByHour = AmountOf(c.Where(g => g.MeasureKind == TripMeasureKind.StartAndEnd).Select(g => g.Amount)),
                ByWeight = AmountOf(c.Where(g => g.MeasureKind == TripMeasureKind.Weight).Select(g => g.Amount)),
                ByDistance = AmountOf(c.Where(g => g.MeasureKind == TripMeasureKind.Distance).Select(g => g.Amount)),
                ByTrip = AmountOf(c.Where(g => g.MeasureKind == TripMeasureKind.StartOnly).Select(g => g.Amount)),
                NightTrips = c.Sum(g => g.NightTrips),
                NightAmount = c.Sum(g => g.NightAmount),
                Amount = c.Sum(g => g.Amount),
            })
            .ToList();

        if (sums.Count == 0)
        {
            return new StatementsResponse(null, [], null, 0);
        }

        var issues = await trips
            .WhereOpenIssue(_db)
            .GroupBy(t => t.CustomerId)
            .Select(g => new { CustomerId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.CustomerId, g => g.Count, cancellationToken);

        var names = await _registry.DescribeAsync([], [.. sums.Select(s => s.CustomerId)], [], cancellationToken);

        var rows = sums
            .Select(s => new StatementRowDto(
                names.CustomerOf(s.CustomerId),
                s.Trips,
                s.ByHour,
                s.ByWeight,
                s.ByDistance,
                s.ByTrip,
                s.NightTrips,
                s.NightAmount,
                s.Amount,
                issues.GetValueOrDefault(s.CustomerId)))
            .OrderByDescending(r => r.Amount)
            .ThenBy(r => r.Customer!.CompanyName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(r => r.Customer!.Id)
            .ToList();

        var totals = new StatementRowDto(
            null,
            rows.Sum(r => r.Trips),
            AmountOf(rows.Select(r => r.ByHour).OfType<decimal>()),
            AmountOf(rows.Select(r => r.ByWeight).OfType<decimal>()),
            AmountOf(rows.Select(r => r.ByDistance).OfType<decimal>()),
            AmountOf(rows.Select(r => r.ByTrip).OfType<decimal>()),
            rows.Sum(r => r.NightTrips),
            rows.Sum(r => r.NightAmount),
            rows.Sum(r => r.Amount),
            rows.Sum(r => r.OpenIssues));

        return new StatementsResponse(
            new StatementFigures(totals.Trips, rows.Count, totals.Amount), rows, totals, totals.OpenIssues);
    }

    /// <summary>The sum of <paramref name="amounts"/>; <c>null</c> when there is none.</summary>
    private static decimal? AmountOf(IEnumerable<decimal> amounts)
    {
        var all = amounts.ToList();
        return all.Count == 0 ? null : all.Sum();
    }
}
