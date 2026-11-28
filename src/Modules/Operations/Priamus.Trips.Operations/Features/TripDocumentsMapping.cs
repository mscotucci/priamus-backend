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
}
