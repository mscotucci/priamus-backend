using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
using Priamus.Trips.Operations.Application.Abstractions;
using Priamus.Trips.Operations.Application.Services;
using Priamus.Trips.Operations.Domain.Attachments;
using Priamus.Trips.Operations.Domain.Trips;
using Priamus.Trips.Operations.Persistence;
using Priamus.Trips.SharedKernel.Results;
using Priamus.Trips.SharedKernel.Security;
using Priamus.Trips.SharedKernel.Time;

namespace Priamus.Trips.Operations.Features.AddAttachment;

/// <summary>
/// Handles <c>PUT /api/operations/driver/trips/{tripId}/attachments/{attachmentId}</c>: keeps a photo or a
/// PDF of one document of the driver's trip. The trip row is never touched.
/// </summary>
internal sealed class AddAttachmentHandler
{
    private const string PrimaryKeyName = "PK_trip_attachments";
    private const double BytesPerMegabyte = 1024 * 1024;
    private static readonly byte[] JpegSignature = [0xFF, 0xD8, 0xFF];
    private static readonly byte[] PdfSignature = "%PDF-"u8.ToArray();

    private readonly OperationsDbContext _db;
    private readonly IAttachmentStore _store;
    private readonly AttachmentsOptions _options;
    private readonly IClock _clock;
    private readonly ICurrentUser _currentUser;
    private readonly ErrorMessageArguments _messageArguments;
    private readonly ILogger<AddAttachmentHandler> _logger;

    public AddAttachmentHandler(
        OperationsDbContext db,
        IAttachmentStore store,
        IOptions<AttachmentsOptions> options,
        IClock clock,
        ICurrentUser currentUser,
        ErrorMessageArguments messageArguments,
        ILogger<AddAttachmentHandler> logger)
    {
        _db = db;
        _store = store;
        _options = options.Value;
        _clock = clock;
        _currentUser = currentUser;
        _messageArguments = messageArguments;
        _logger = logger;
    }

    /// <summary>
    /// A document that is not one of <see cref="TripDocument"/> is <see cref="AttachmentErrors.InvalidDocument"/>.
    /// A trip that is unknown, deleted, another driver's or out of the window, and an id already used by another
    /// trip or removed, are <see cref="AttachmentErrors.NotFound"/>. The same id sent again for the same trip
    /// returns the attachment kept, unchanged. Otherwise, in this order: a trip already holding the most files is
    /// <see cref="AttachmentErrors.TooMany"/>, a body longer than the limit is
    /// <see cref="AttachmentErrors.TooLarge"/>, and one that does not start as a JPEG or a PDF is
    /// <see cref="AttachmentErrors.UnsupportedFile"/>. The file is stored first and the row saved after; when
    /// the save fails the file is deleted again, unless the save was cancelled (the commit may have landed) or the id
    /// was saved meanwhile by a competing request: then, for the same trip, the row owns the key, whose file this request
    /// has already overwritten (harmless: a client reuses an id only for the same file), and the answer is the
    /// one for a retry; for another trip the file is deleted and the answer is
    /// <see cref="AttachmentErrors.NotFound"/>.
    /// </summary>
    /// <param name="tripId">The trip.</param>
    /// <param name="attachmentId">The identifier the client chose.</param>
    /// <param name="document">The document the file is of.</param>
    /// <param name="body">The file.</param>
    /// <param name="declaredLength">The length the request declared, when it declared one.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    public async Task<Result<AddAttachmentOutcome>> HandleAsync(
        Guid tripId,
        Guid attachmentId,
        TripDocument document,
        Stream body,
        long? declaredLength,
        CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined(document))
        {
            return AttachmentErrors.InvalidDocument;
        }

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

        // The query filter hides a removed attachment: it is read with the filter ignored so that its id is not
        // taken again.
        var attachmentKey = new TripAttachmentId(attachmentId);
        var existing = await _db.TripAttachments.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == attachmentKey, cancellationToken);
        if (existing is not null)
        {
            return AnswerForExisting(existing, id);
        }

        var kept = await _db.TripAttachments.CountAsync(a => a.TripId == id, cancellationToken);
        if (kept >= _options.MaxPerTrip)
        {
            _messageArguments.Set(_options.MaxPerTrip);
            return AttachmentErrors.TooMany;
        }

        var content = await ReadWithinLimitAsync(body, declaredLength, cancellationToken);
        if (content is null)
        {
            _messageArguments.Set(_options.MaxFileBytes / BytesPerMegabyte);
            return AttachmentErrors.TooLarge;
        }

        var fileKind = FileKindOf(content);
        if (fileKind is null)
        {
            return AttachmentErrors.UnsupportedFile;
        }

        var attachment = TripAttachment.Add(
            attachmentKey,
            id,
            document,
            fileKind.Value,
            content.Length,
            _clock.UtcNow,
            _currentUser.UserId);

        var key = AttachmentKey.For(id, attachmentKey);
        await _store.PutAsync(key, content, cancellationToken);
        try
        {
            _db.TripAttachments.Add(attachment);
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg
                  && pg.ConstraintName == PrimaryKeyName)
        {
            // The same id was saved meanwhile. On this trip its row owns the key: this request's PutAsync has
            // already overwritten the file under it, which is harmless because a client reuses an id only for the
            // same file; the file is left alone and the request is answered as a retry of the one that was first. On another trip the
            // row owns a different key, so this request's file belongs to no row.
            _db.Entry(attachment).State = EntityState.Detached;
            var saved = await _db.TripAttachments.IgnoreQueryFilters().AsNoTracking()
                .FirstOrDefaultAsync(a => a.Id == attachmentKey, cancellationToken);
            if (saved is null)
            {
                // No row owns this key then.
                await TryDeleteAsync(key);
                throw;
            }

            if (saved.TripId != id)
            {
                await TryDeleteAsync(key);
            }

            return AnswerForExisting(saved, id);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // A cancelled save is left alone: the commit may have landed and then the row owns the file.
            await TryDeleteAsync(key);
            throw;
        }

        return new AddAttachmentOutcome(TripAttachmentDto.From(attachment), Created: true);
    }

    /// <summary>
    /// The answer when the id is already kept: the attachment itself when it is on this trip and not removed
    /// (a retry), otherwise <see cref="AttachmentErrors.NotFound"/>.
    /// </summary>
    private static Result<AddAttachmentOutcome> AnswerForExisting(TripAttachment existing, TripId tripId) =>
        existing.TripId == tripId && existing.RemovedAt is null
            ? new AddAttachmentOutcome(TripAttachmentDto.From(existing), Created: false)
            : AttachmentErrors.NotFound;

    /// <summary>Deletes the file of a row that was not saved; a failure is logged, never raised over the original one.</summary>
    private async Task TryDeleteAsync(string key)
    {
        try
        {
            await _store.DeleteAsync(key, CancellationToken.None);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Could not delete the file {Key} of an attachment that was not saved.", key);
        }
    }

    private static AttachmentFileKind? FileKindOf(MemoryStream content)
    {
        var bytes = content.GetBuffer().AsSpan(0, (int)content.Length);
        if (bytes.StartsWith(JpegSignature))
        {
            return AttachmentFileKind.Jpeg;
        }

        return bytes.StartsWith(PdfSignature) ? AttachmentFileKind.Pdf : null;
    }

    /// <summary>
    /// Reads the body into memory, stopping as soon as it is longer than the limit. Returns <c>null</c> when it is.
    /// </summary>
    private async Task<MemoryStream?> ReadWithinLimitAsync(
        Stream body, long? declaredLength, CancellationToken cancellationToken)
    {
        var limit = _options.MaxFileBytes;
        if (declaredLength > limit)
        {
            return null;
        }

        var content = new MemoryStream();
        var chunk = new byte[81920];
        try
        {
            int read;
            while ((read = await body.ReadAsync(chunk, cancellationToken)) > 0)
            {
                if (content.Length + read > limit)
                {
                    return null;
                }

                content.Write(chunk, 0, read);
            }
        }
        catch (BadHttpRequestException exception) when (exception.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            return null;
        }

        content.Position = 0;
        return content;
    }
}
