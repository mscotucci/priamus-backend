using Microsoft.EntityFrameworkCore;
using Priamus.Trips.Operations.Domain.Attachments;
using Priamus.Trips.Operations.Domain.Trips;
using Priamus.Trips.Operations.Persistence;
using Priamus.Trips.Registry.Contracts;
using Priamus.Trips.SharedKernel.Results;
using Priamus.Trips.SharedKernel.Security;
using Priamus.Trips.SharedKernel.Time;

namespace Priamus.Trips.Operations.Features.GetTripDocuments;

/// <summary>
/// Handles <c>GET /api/operations/driver/trips/{tripId}/documents</c>: the documents of one trip of the
/// driver with the files attached to each.
/// </summary>
internal sealed class GetTripDocumentsHandler
{
    private readonly OperationsDbContext _db;
    private readonly ITripRegistry _registry;
    private readonly IClock _clock;
    private readonly ICurrentUser _currentUser;

    public GetTripDocumentsHandler(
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
    /// A trip that is unknown, deleted, another driver's or out of the window is
    /// <see cref="AttachmentErrors.NotFound"/>. Otherwise the trip and its three documents, the required ones
    /// first, with the attachments not removed in the order they were added.
    /// </summary>
    /// <param name="tripId">The trip.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    public async Task<Result<TripDocumentsResponse>> HandleAsync(Guid tripId, CancellationToken cancellationToken)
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

        var documents = (await trip.DocumentsAsync(_db, _registry, cancellationToken))
            .Select(d => new TripDocumentDto(d.Document, d.Required, d.Attachments))
            .ToList();

        return new TripDocumentsResponse(await trip.ToDtoAsync(_registry, cancellationToken), documents);
    }
}
