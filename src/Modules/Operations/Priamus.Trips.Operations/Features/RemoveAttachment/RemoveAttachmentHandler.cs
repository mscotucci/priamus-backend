using Microsoft.EntityFrameworkCore;
using Priamus.Trips.Operations.Domain.Attachments;
using Priamus.Trips.Operations.Domain.Trips;
using Priamus.Trips.Operations.Persistence;
using Priamus.Trips.SharedKernel.Results;
using Priamus.Trips.SharedKernel.Security;
using Priamus.Trips.SharedKernel.Time;

namespace Priamus.Trips.Operations.Features.RemoveAttachment;

/// <summary>
/// Handles <c>DELETE /api/operations/driver/trips/{tripId}/attachments/{attachmentId}</c>: marks an
/// attachment as removed. The row and the file are kept.
/// </summary>
internal sealed class RemoveAttachmentHandler
{
    private readonly OperationsDbContext _db;
    private readonly IClock _clock;
    private readonly ICurrentUser _currentUser;

    public RemoveAttachmentHandler(OperationsDbContext db, IClock clock, ICurrentUser currentUser)
    {
        _db = db;
        _clock = clock;
        _currentUser = currentUser;
    }

    /// <summary>
    /// A trip that is unknown, deleted, another driver's or out of the window, and an attachment that is
    /// unknown or of another trip, are <see cref="AttachmentErrors.NotFound"/>. An attachment already removed,
    /// or removed meanwhile by a competing request, succeeds without a change. Otherwise it is marked removed now by the current user.
    /// </summary>
    public async Task<Result> HandleAsync(Guid tripId, Guid attachmentId, CancellationToken cancellationToken)
    {
        // The Driver policy requires the claim, so a handler reached without it is a wiring bug.
        var driverId = _currentUser.DriverId
            ?? throw new InvalidOperationException("The session names no driver.");

        var id = new TripId(tripId);
        var trip = await _db.Trips.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id, cancellationToken);
        if (trip is null
            || trip.DriverId != driverId
            || !TripAttachment.WindowAllows(
                trip, _clock.TodayInItaly(), await _db.AttachedDocumentsAsync(id, cancellationToken)))
        {
            return AttachmentErrors.NotFound;
        }

        // The query filter hides a removed attachment: it is read with the filter ignored so that a repeated
        // removal finds it and leaves it as it is.
        var key = new TripAttachmentId(attachmentId);
        var attachment = await _db.TripAttachments.IgnoreQueryFilters()
            .FirstOrDefaultAsync(a => a.Id == key && a.TripId == id, cancellationToken);
        if (attachment is null)
        {
            return AttachmentErrors.NotFound;
        }

        if (attachment.RemovedAt is not null)
        {
            return Result.Success();
        }

        attachment.Remove(_clock.UtcNow, _currentUser.UserId);
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // A competing removal saved first and moved the version: when the row is now removed the outcome is
            // the one asked for.
            _db.Entry(attachment).State = EntityState.Detached;
            var current = await _db.TripAttachments.IgnoreQueryFilters().AsNoTracking()
                .FirstOrDefaultAsync(a => a.Id == key, cancellationToken);
            if (current?.RemovedAt is null)
            {
                throw;
            }
        }

        return Result.Success();
    }
}
