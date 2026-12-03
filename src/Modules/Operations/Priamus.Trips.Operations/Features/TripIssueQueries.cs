using Priamus.Trips.Operations.Domain.Attachments;
using Priamus.Trips.Operations.Domain.Trips;
using Priamus.Trips.Operations.Persistence;

namespace Priamus.Trips.Operations.Features;

/// <summary>The rule of <c>TripIssue</c> as a selection of trips, for the reads that list or count issues.</summary>
internal static class TripIssueQueries
{
    private static readonly string DeliveryNote = nameof(TripDocument.DeliveryNote);
    private static readonly string DeliverySlip = nameof(TripDocument.DeliverySlip);
    private static readonly string WasteForm = nameof(TripDocument.WasteForm);

    /// <summary>
    /// The open issues among <paramref name="trips"/>: ended, not accepted, and with at least one of the three
    /// trip documents required by the trip and with no attachment not removed. It is <c>TripIssue.IsOpen</c> in
    /// SQL; a test keeps the two in agreement.
    /// </summary>
    /// <param name="trips">The trips to select from.</param>
    /// <param name="db">The database that holds the attachments.</param>
    public static IQueryable<Trip> WhereOpenIssue(this IQueryable<Trip> trips, OperationsDbContext db)
    {
        ArgumentNullException.ThrowIfNull(trips);
        ArgumentNullException.ThrowIfNull(db);

        var attachments = db.TripAttachments;

        return trips.Where(t =>
            t.End != null
            && t.IssueAcceptedAt == null
            && ((t.RequiredDocuments.Contains(DeliveryNote)
                    && !attachments.Any(a => a.TripId == t.Id && a.Document == TripDocument.DeliveryNote))
                || (t.RequiredDocuments.Contains(DeliverySlip)
                    && !attachments.Any(a => a.TripId == t.Id && a.Document == TripDocument.DeliverySlip))
                || (t.RequiredDocuments.Contains(WasteForm)
                    && !attachments.Any(a => a.TripId == t.Id && a.Document == TripDocument.WasteForm))));
    }
}
