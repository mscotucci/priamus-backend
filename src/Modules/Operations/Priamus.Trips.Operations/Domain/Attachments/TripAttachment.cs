using Priamus.Trips.Operations.Domain.Issues;
using Priamus.Trips.Operations.Domain.Trips;
using Priamus.Trips.SharedKernel.Domain;
using Priamus.Trips.SharedKernel.Security;

namespace Priamus.Trips.Operations.Domain.Attachments;

/// <summary>
/// A photo or a PDF of one document of one trip. It is an aggregate of its own, so that adding or removing a
/// file never touches the trip row or its version: a trip does not change because of an attachment
/// (ADR 0016). An attachment is never deleted: a removed one stays, marked with who removed it and when.
/// </summary>
public sealed class TripAttachment : AggregateRoot
{
    private TripAttachment()
    {
        // EF only. Members are populated by EF Core via property setters/backing fields.
    }

    private TripAttachment(
        TripAttachmentId id,
        TripId tripId,
        TripDocument document,
        AttachmentFileKind fileKind,
        long sizeBytes,
        DateTime addedAt,
        UserId addedBy)
    {
        Id = id;
        TripId = tripId;
        Document = document;
        FileKind = fileKind;
        SizeBytes = sizeBytes;
        AddedAt = addedAt;
        AddedBy = addedBy;
    }

    /// <summary>The identifier the client chose.</summary>
    public TripAttachmentId Id { get; private set; }

    /// <summary>The trip the attachment belongs to.</summary>
    public TripId TripId { get; private set; }

    /// <summary>The document the file is of.</summary>
    public TripDocument Document { get; private set; }

    /// <summary>The kind of file kept.</summary>
    public AttachmentFileKind FileKind { get; private set; }

    /// <summary>The size of the file in bytes.</summary>
    public long SizeBytes { get; private set; }

    /// <summary>When the attachment was added (UTC).</summary>
    public DateTime AddedAt { get; private set; }

    /// <summary>The user who added the attachment.</summary>
    public UserId AddedBy { get; private set; }

    /// <summary>When the attachment was removed (UTC); <c>null</c> when it was not.</summary>
    public DateTime? RemovedAt { get; private set; }

    /// <summary>The user who removed the attachment; <c>null</c> when it was not removed.</summary>
    public UserId? RemovedBy { get; private set; }

    /// <summary>
    /// Tells whether a driver can add, see and remove attachments of <paramref name="trip"/> on
    /// <paramref name="today"/>: a trip in progress, or ended on one of the last seven days (the trips of
    /// the driver's recent list), or ended and an open issue whatever its day. A planned or deleted trip, and
    /// an older ended trip that is not an open issue, allow none.
    /// </summary>
    /// <param name="trip">The trip the attachment belongs to.</param>
    /// <param name="today">Today in Italy.</param>
    /// <param name="attached">The documents of the trip that have an attachment not removed.</param>
    public static bool WindowAllows(Trip trip, DateOnly today, IReadOnlySet<TripDocument> attached)
    {
        ArgumentNullException.ThrowIfNull(trip);
        ArgumentNullException.ThrowIfNull(attached);

        if (trip.DeletedAt is not null)
        {
            return false;
        }

        return trip.State switch
        {
            TripState.InProgress => true,
            TripState.Ended => trip.Day!.Value >= Trip.FirstDayOfLastSevenDays(today)
                || TripIssue.IsOpen(trip, attached),
            _ => false,
        };
    }

    /// <summary>Adds an attachment to a trip. The window and the limits are checked before, by the handler.</summary>
    /// <param name="id">The identifier the client chose.</param>
    /// <param name="tripId">The trip.</param>
    /// <param name="document">The document the file is of.</param>
    /// <param name="fileKind">The kind of file.</param>
    /// <param name="sizeBytes">The size of the file in bytes.</param>
    /// <param name="addedAt">When the attachment is added (UTC).</param>
    /// <param name="addedBy">The user who adds it.</param>
    public static TripAttachment Add(
        TripAttachmentId id,
        TripId tripId,
        TripDocument document,
        AttachmentFileKind fileKind,
        long sizeBytes,
        DateTime addedAt,
        UserId addedBy) =>
        new(id, tripId, document, fileKind, sizeBytes, addedAt, addedBy);

    /// <summary>
    /// Marks the attachment as removed, with who and when. Removing it again keeps the first removal.
    /// </summary>
    /// <param name="at">When the attachment is removed (UTC).</param>
    /// <param name="by">The user who removes it.</param>
    public void Remove(DateTime at, UserId by)
    {
        if (RemovedAt is not null)
        {
            return;
        }

        RemovedAt = at;
        RemovedBy = by;
        IncrementVersion();
    }
}
