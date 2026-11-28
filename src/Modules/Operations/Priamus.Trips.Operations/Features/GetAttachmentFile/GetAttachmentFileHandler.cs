using Microsoft.EntityFrameworkCore;
using Priamus.Trips.Operations.Application.Abstractions;
using Priamus.Trips.Operations.Domain.Attachments;
using Priamus.Trips.Operations.Domain.Trips;
using Priamus.Trips.Operations.Persistence;
using Priamus.Trips.SharedKernel.Results;

namespace Priamus.Trips.Operations.Features.GetAttachmentFile;

/// <summary>
/// Handles <c>GET /api/operations/backoffice/trips/{tripId}/attachments/{attachmentId}/file</c>: the file of
/// one attachment, as it was stored.
/// </summary>
internal sealed class GetAttachmentFileHandler
{
    private readonly OperationsDbContext _db;
    private readonly IAttachmentStore _store;

    public GetAttachmentFileHandler(OperationsDbContext db, IAttachmentStore store)
    {
        _db = db;
        _store = store;
    }

    /// <summary>
    /// A trip that is unknown or deleted, an attachment that is unknown, removed or of another trip,
    /// or a file the store does not hold is <see cref="AttachmentErrors.NotFound"/>. Otherwise the file's
    /// stream, which the caller disposes, with the media type of its kind.
    /// </summary>
    /// <param name="tripId">The trip.</param>
    /// <param name="attachmentId">The attachment.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    public async Task<Result<AttachmentFile>> HandleAsync(
        Guid tripId, Guid attachmentId, CancellationToken cancellationToken)
    {
        var id = new TripId(tripId);
        var trip = await _db.Trips.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id, cancellationToken);
        if (trip is null)
        {
            return AttachmentErrors.NotFound;
        }

        var key = new TripAttachmentId(attachmentId);
        var attachment = await _db.TripAttachments.AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == key && a.TripId == id, cancellationToken);
        if (attachment is null)
        {
            return AttachmentErrors.NotFound;
        }

        var content = await _store.OpenAsync(AttachmentKey.For(id, key), cancellationToken);
        if (content is null)
        {
            return AttachmentErrors.NotFound;
        }

        return new AttachmentFile(
            content,
            attachment.FileKind == AttachmentFileKind.Pdf ? "application/pdf" : "image/jpeg");
    }
}

/// <summary>The file of an attachment.</summary>
/// <param name="Content">The stream of its bytes; the caller disposes it.</param>
/// <param name="ContentType">The media type saved for its kind.</param>
internal sealed record AttachmentFile(Stream Content, string ContentType);
