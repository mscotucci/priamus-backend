namespace Priamus.Trips.Operations.Application.Abstractions;

/// <summary>
/// Where the files of trip attachments live (ADR 0018). A store only stores: it is addressed by keys the
/// backend makes with <c>AttachmentKey</c>, and it refuses any other key. Content type, size and authorship
/// belong to the attachment's row, never to the store.
/// </summary>
public interface IAttachmentStore
{
    /// <summary>Writes <paramref name="content"/> under <paramref name="key"/>, replacing a file already there.</summary>
    Task PutAsync(string key, Stream content, CancellationToken cancellationToken);

    /// <summary>Opens the file under <paramref name="key"/> for reading; <c>null</c> when there is none.</summary>
    Task<Stream?> OpenAsync(string key, CancellationToken cancellationToken);

    /// <summary>Deletes the file under <paramref name="key"/>; nothing happens when there is none.</summary>
    Task DeleteAsync(string key, CancellationToken cancellationToken);

    /// <summary>Lists the files kept under an attachment key, in no promised order.</summary>
    IAsyncEnumerable<StoredAttachmentFile> ListAsync(CancellationToken cancellationToken);
}

/// <summary>A file the store keeps: its key and when it was last written.</summary>
public sealed record StoredAttachmentFile(string Key, DateTimeOffset LastModified);
