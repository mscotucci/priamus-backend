using Priamus.Trips.Operations.Domain.Trips;

namespace Priamus.Trips.Operations.Features;

/// <summary>A period as a selection of trips, for the reads that sum or list the trips of a period.</summary>
internal static class TripPeriodQueries
{
    /// <summary>
    /// The trips among <paramref name="trips"/> that are ended and whose day is in <paramref name="from"/> to
    /// <paramref name="to"/>, both included: the selection of the statements. Planned, in progress and deleted
    /// trips are never in it.
    /// </summary>
    /// <param name="trips">The trips to select from.</param>
    /// <param name="from">The first day of the period.</param>
    /// <param name="to">The last day of the period.</param>
    public static IQueryable<Trip> WhereEndedBetween(this IQueryable<Trip> trips, DateOnly from, DateOnly to)
    {
        ArgumentNullException.ThrowIfNull(trips);

        return trips.Where(t => t.End != null && t.Day >= from && t.Day <= to);
    }
}
