using Priamus.Trips.Operations.Domain.Attachments;
using Priamus.Trips.Operations.Domain.Trips;

namespace Priamus.Trips.Operations.Domain.Issues;

/// <summary>
/// The rule of an issue: an ended trip that misses a trip document its contract required. It is read from
/// the trip and its attachments, never stored; every read and the acceptance use these two functions.
/// </summary>
public static class TripIssue
{
    /// <summary>
    /// The trip documents the contract of an ended trip required and that have no attachment, in the order
    /// of <see cref="TripDocument"/>; empty for a trip that is not ended.
    /// </summary>
    /// <param name="trip">The trip.</param>
    /// <param name="attached">The documents of the trip that have an attachment not removed.</param>
    public static IReadOnlyList<TripDocument> MissingDocuments(Trip trip, IReadOnlySet<TripDocument> attached)
    {
        ArgumentNullException.ThrowIfNull(trip);
        ArgumentNullException.ThrowIfNull(attached);

        return trip.State == TripState.Ended
            ? [.. TripDocumentLayout.Required(trip.RequiredDocuments).Where(d => !attached.Contains(d))]
            : [];
    }

    /// <summary>
    /// Tells whether the trip is an open issue: ended, not accepted, and with at least one required document
    /// missing.
    /// </summary>
    /// <param name="trip">The trip.</param>
    /// <param name="attached">The documents of the trip that have an attachment not removed.</param>
    public static bool IsOpen(Trip trip, IReadOnlySet<TripDocument> attached) =>
        trip.IssueAcceptedAt is null && MissingDocuments(trip, attached).Count > 0;
}
