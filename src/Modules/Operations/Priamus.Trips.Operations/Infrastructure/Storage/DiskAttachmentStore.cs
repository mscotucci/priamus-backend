using Priamus.Trips.Operations.Application.Abstractions;
using Priamus.Trips.Operations.Domain.Attachments;

namespace Priamus.Trips.Operations.Infrastructure.Storage;

/// <summary>
/// An <see cref="IAttachmentStore"/> that keeps files in a folder of the local disk (ADR 0018). The path of a
/// file is the root plus a key of the shape <see cref="AttachmentKey"/> makes; any other key is refused, so
/// nothing a user sent can leave the root.
/// </summary>
public sealed class DiskAttachmentStore : IAttachmentStore
{
    private readonly string _root;
    private readonly string _rootPrefix;

    /// <summary>Creates a store below <paramref name="root"/>; folders are created as files are put.</summary>
    public DiskAttachmentStore(string root)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        _root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));

        // A drive root (such as C:\) keeps its separator when trimmed; any other folder gets one.
        _rootPrefix = Path.EndsInDirectorySeparator(_root) ? _root : _root + Path.DirectorySeparatorChar;
    }

    /// <inheritdoc />
    public async Task PutAsync(string key, Stream content, CancellationToken cancellationToken)
    {
        var path = PathOf(key);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        // Written beside the target and moved into place, so a reader never finds half a file.
        var temporary = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            await using (var target = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                await content.CopyToAsync(target, cancellationToken);
            }

            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary))
            {
                File.Delete(temporary);
            }
        }
    }

    /// <inheritdoc />
    public Task<Stream?> OpenAsync(string key, CancellationToken cancellationToken)
    {
        var path = PathOf(key);
        if (!File.Exists(path))
        {
            return Task.FromResult<Stream?>(null);
        }

        try
        {
            return Task.FromResult<Stream?>(
                new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true));
        }
        catch (FileNotFoundException)
        {
            return Task.FromResult<Stream?>(null);
        }
    }

    /// <inheritdoc />
    public Task DeleteAsync(string key, CancellationToken cancellationToken)
    {
        var path = PathOf(key);
        if (File.Exists(path))
        {
            File.Delete(path);
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public IAsyncEnumerable<StoredAttachmentFile> ListAsync(CancellationToken cancellationToken) =>
        Files().ToAsyncEnumerable();

    private IEnumerable<StoredAttachmentFile> Files()
    {
        var folder = Path.Combine(_root, "trips");
        if (!Directory.Exists(folder))
        {
            yield break;
        }

        // Read whole before the first file is returned, so that a caller may delete while it goes through them.
        foreach (var path in Directory.GetFiles(folder, "*", SearchOption.AllDirectories))
        {
            var key = Path.GetRelativePath(_root, path).Replace(Path.DirectorySeparatorChar, '/');
            if (AttachmentKey.IsValid(key))
            {
                yield return new StoredAttachmentFile(key, new DateTimeOffset(File.GetLastWriteTimeUtc(path), TimeSpan.Zero));
            }
        }
    }

    private string PathOf(string key)
    {
        if (!AttachmentKey.IsValid(key))
        {
            throw new ArgumentException("Not an attachment key.", nameof(key));
        }

        var path = Path.GetFullPath(Path.Combine(_root, key));
        if (!path.StartsWith(_rootPrefix, StringComparison.Ordinal))
        {
            throw new ArgumentException("The key leaves the store's root.", nameof(key));
        }

        return path;
    }
}
