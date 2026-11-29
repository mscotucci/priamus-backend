using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Priamus.Trips.Operations.Application.Abstractions;
using Priamus.Trips.Operations.Domain.Attachments;
using Priamus.Trips.Operations.Persistence;
using Priamus.Trips.SharedKernel.Time;

namespace Priamus.Trips.Operations.Application.Services;

/// <summary>
/// Deletes from the attachment store the files no attachment row owns. A request cancelled before its commit
/// can leave such a file (ADR 0018); a file younger than <see cref="AttachmentsOptions.OrphanGracePeriod"/> is
/// left alone, because its row may still be on its way. A removed attachment keeps its row, so its file stays
/// (RNF-10).
/// </summary>
internal sealed class OrphanAttachmentSweep
{
    private const int BatchSize = 200;

    private readonly OperationsDbContext _db;
    private readonly IAttachmentStore _store;
    private readonly AttachmentsOptions _options;
    private readonly IClock _clock;

    public OrphanAttachmentSweep(
        OperationsDbContext db, IAttachmentStore store, IOptions<AttachmentsOptions> options, IClock clock)
    {
        _db = db;
        _store = store;
        _options = options.Value;
        _clock = clock;
    }

    /// <summary>Goes through the whole store once.</summary>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>How many files were deleted.</returns>
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var cutoff = _clock.UtcNowOffset - _options.OrphanGracePeriod;
        var deleted = 0;
        var batch = new List<string>(BatchSize);
        await foreach (var file in _store.ListAsync(cancellationToken))
        {
            if (file.LastModified > cutoff)
            {
                continue;
            }

            batch.Add(file.Key);
            if (batch.Count == BatchSize)
            {
                deleted += await DeleteOrphansAsync(batch, cancellationToken);
                batch.Clear();
            }
        }

        return deleted + await DeleteOrphansAsync(batch, cancellationToken);
    }

    private async Task<int> DeleteOrphansAsync(List<string> keys, CancellationToken cancellationToken)
    {
        if (keys.Count == 0)
        {
            return 0;
        }

        // The last segment of a key is the attachment's id; a removed attachment still owns its file.
        var ids = keys
            .Select(key => new TripAttachmentId(Guid.ParseExact(key[(key.LastIndexOf('/') + 1)..], "N")))
            .ToList();
        var rows = await _db.TripAttachments.IgnoreQueryFilters().AsNoTracking()
            .Where(a => ids.Contains(a.Id))
            .Select(a => new { a.TripId, a.Id })
            .ToListAsync(cancellationToken);
        var owned = rows.Select(row => AttachmentKey.For(row.TripId, row.Id)).ToHashSet(StringComparer.Ordinal);

        var deleted = 0;
        foreach (var key in keys.Where(key => !owned.Contains(key)))
        {
            await _store.DeleteAsync(key, cancellationToken);
            deleted++;
        }

        return deleted;
    }
}
