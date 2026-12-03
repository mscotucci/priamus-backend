using Microsoft.EntityFrameworkCore;
using Priamus.Trips.Operations.Domain.Issues;
using Priamus.Trips.Operations.Domain.Trips;
using Priamus.Trips.Operations.Persistence;
using Priamus.Trips.SharedKernel.Results;
using Priamus.Trips.SharedKernel.Security;
using Priamus.Trips.SharedKernel.Time;

namespace Priamus.Trips.Operations.Features.AcceptIssue;

/// <summary>
/// Handles <c>POST /api/operations/backoffice/trips/{tripId}/issue-acceptance</c>: accepts the documents an
/// ended trip misses, with a reason, on the trip's own row.
/// </summary>
internal sealed class AcceptIssueHandler
{
    private readonly OperationsDbContext _db;
    private readonly IClock _clock;
    private readonly ICurrentUser _currentUser;

    public AcceptIssueHandler(OperationsDbContext db, IClock clock, ICurrentUser currentUser)
    {
        _db = db;
        _clock = clock;
        _currentUser = currentUser;
    }

    /// <summary>
    /// A trip that is unknown, deleted or not ended is <see cref="TripErrors.NotFound"/>. Otherwise the
    /// acceptance is made now by the current user, or refused by <see cref="Trip.AcceptIssue"/>. A save lost to
    /// a competing act on the same trip (its version changed) is answered by reading the trip again, once: the
    /// competing acceptance makes it <see cref="IssueErrors.AlreadyAccepted"/>.
    /// </summary>
    /// <param name="tripId">The trip.</param>
    /// <param name="request">The reason.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    public Task<Result> HandleAsync(Guid tripId, AcceptIssueRequest request, CancellationToken cancellationToken) =>
        HandleAsync(tripId, request, isRetry: false, cancellationToken);

    private async Task<Result> HandleAsync(
        Guid tripId, AcceptIssueRequest request, bool isRetry, CancellationToken cancellationToken)
    {
        var id = new TripId(tripId);
        var trip = await _db.Trips.FirstOrDefaultAsync(t => t.Id == id, cancellationToken);
        if (trip is null || trip.State != TripState.Ended)
        {
            return TripErrors.NotFound;
        }

        var attached = await _db.AttachedDocumentsAsync(id, cancellationToken);
        var accepted = trip.AcceptIssue(request.Reason, _clock.UtcNow, _currentUser.UserId, attached);
        if (accepted.IsFailure)
        {
            return accepted.Error;
        }

        if (!await _db.TrySaveTripAsync(isRetry, cancellationToken))
        {
            return await HandleAsync(tripId, request, isRetry: true, cancellationToken);
        }

        return Result.Success();
    }
}
