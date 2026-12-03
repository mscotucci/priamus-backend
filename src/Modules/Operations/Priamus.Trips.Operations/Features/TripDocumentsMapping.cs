using Microsoft.EntityFrameworkCore;
using Priamus.Trips.Operations.Domain.Attachments;
using Priamus.Trips.Operations.Domain.Trips;
using Priamus.Trips.Operations.Persistence;
using Priamus.Trips.Registry.Contracts;

namespace Priamus.Trips.Operations.Features;

/// <summary>Reads the documents a trip requires.</summary>
internal static class TripDocumentsMapping
{
    /// <summary>
    /// The names of the documents <paramref name="trip"/> requires: the ones saved on it when it ended, or,
    /// while it is in progress, the ones of the contract in force for its customer on its day.
    /// </summary>
    /// <param name="trip">An ended trip or a trip in progress.</param>
    /// <param name="registry">The registry that knows the contracts.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    public static async Task<IReadOnlyList<string>> RequiredDocumentNamesAsync(
        this Trip trip, ITripRegistry registry, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(trip);
        ArgumentNullException.ThrowIfNull(registry);

        return trip.State == TripState.Ended
            ? trip.RequiredDocuments
            : await registry.FindRequiredDocumentsAsync(trip.CustomerId, trip.Day!.Value, cancellationToken);
    }

    /// <summary>
    /// The three trip documents of <paramref name="trip"/> in the order a driver is shown them (the required
    /// ones first), each with the attachments not removed in the order they were added.
    /// </summary>
    /// <param name="trip">An ended trip or a trip in progress.</param>
    /// <param name="db">The database that holds the attachments.</param>
    /// <param name="registry">The registry that knows the contracts.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    public static async Task<IReadOnlyList<(TripDocument Document, bool Required, IReadOnlyList<TripAttachmentDto> Attachments)>>
        DocumentsAsync(
            this Trip trip, OperationsDbContext db, ITripRegistry registry, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(trip);
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(registry);

        var attachments = await db.TripAttachments.AsNoTracking()
            .Where(a => a.TripId == trip.Id)
            .OrderBy(a => a.AddedAt)
            .ThenBy(a => a.Id)
            .ToListAsync(cancellationToken);

        var required = await trip.RequiredDocumentNamesAsync(registry, cancellationToken);
        return
        [
            .. TripDocumentLayout.Order(required).Select(d => (
                d.Document,
                d.Required,
                (IReadOnlyList<TripAttachmentDto>)[.. attachments.Where(a => a.Document == d.Document).Select(TripAttachmentDto.From)])),
        ];
    }

    /// <summary>
    /// The documents of the trip that have an attachment not removed: the set <c>TripIssue</c> reads.
    /// </summary>
    /// <param name="db">The database that holds the attachments.</param>
    /// <param name="tripId">The trip.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    public static async Task<IReadOnlySet<TripDocument>> AttachedDocumentsAsync(
        this OperationsDbContext db, TripId tripId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);

        return (await db.TripAttachments.AsNoTracking()
            .Where(a => a.TripId == tripId)
            .Select(a => a.Document)
            .Distinct()
            .ToListAsync(cancellationToken)).ToHashSet();
    }

    /// <summary>
    /// The documents that have an attachment not removed, for each of the given trips, in one read. A trip with
    /// none is not a key of the result.
    /// </summary>
    /// <param name="db">The database that holds the attachments.</param>
    /// <param name="tripIds">The trips.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    public static async Task<IReadOnlyDictionary<TripId, IReadOnlySet<TripDocument>>> AttachedDocumentsAsync(
        this OperationsDbContext db, IReadOnlyCollection<TripId> tripIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(tripIds);

        var rows = await db.TripAttachments.AsNoTracking()
            .Where(a => tripIds.Contains(a.TripId))
            .Select(a => new { a.TripId, a.Document })
            .Distinct()
            .ToListAsync(cancellationToken);

        return rows
            .GroupBy(r => r.TripId)
            .ToDictionary(g => g.Key, g => (IReadOnlySet<TripDocument>)g.Select(r => r.Document).ToHashSet());
    }
}
