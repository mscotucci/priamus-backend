using System.Globalization;
using System.Net;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using Priamus.Trips.Operations.Application.Abstractions;
using Priamus.Trips.Operations.Domain.Attachments;
using Priamus.Trips.SharedKernel.Time;

namespace Priamus.Trips.Operations.Infrastructure.Storage;

/// <summary>
/// An <see cref="IAttachmentStore"/> that keeps files in a bucket of an S3-compatible service (ADR 0018). It
/// speaks the S3 REST interface over HTTP with path-style addresses and signs every request with AWS
/// Signature Version 4, with no vendor library. Only keys of the shape <see cref="AttachmentKey"/> makes are
/// accepted, so a path never needs escaping.
/// </summary>
public sealed class S3AttachmentStore : IAttachmentStore, IDisposable
{
    private const string Algorithm = "AWS4-HMAC-SHA256";
    private const string Service = "s3";
    private const string SignedHeaders = "host;x-amz-content-sha256;x-amz-date";
    private const string KeyPrefix = "trips/";
    private static readonly string EmptyPayloadHash = Convert.ToHexStringLower(SHA256.HashData([]));

    private readonly HttpClient _http;
    private readonly string _bucketAddress;
    private readonly S3AttachmentStoreOptions _options;
    private readonly IClock _clock;

    /// <summary>Creates a store on the bucket <paramref name="options"/> names.</summary>
    /// <param name="options">Endpoint, region, bucket and keys; validated by <see cref="AttachmentsOptions"/>.</param>
    /// <param name="clock">Time source of the signature.</param>
    public S3AttachmentStore(S3AttachmentStoreOptions options, IClock clock)
    {
        _options = options;
        _clock = clock;
        _bucketAddress = $"{options.Endpoint.TrimEnd('/')}/{options.Bucket}";

        // One client for the life of the store; connections are renewed so that a change of address is followed.
        _http = new HttpClient(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) });
    }

    /// <summary>How many files a listing asks for at a time.</summary>
    internal int PageSize { get; init; } = 1000;

    /// <inheritdoc />
    public void Dispose() => _http.Dispose();

    /// <inheritdoc />
    public async Task PutAsync(string key, Stream content, CancellationToken cancellationToken)
    {
        var path = PathOf(key);

        // The signature covers the hash of the body, so the body is read twice: it must be rewindable.
        MemoryStream? buffered = null;
        try
        {
            if (!content.CanSeek)
            {
                buffered = new MemoryStream();
                await content.CopyToAsync(buffered, cancellationToken);
                buffered.Position = 0;
                content = buffered;
            }

            using var response = await SendAsync(HttpMethod.Put, path, content, cancellationToken);
            await EnsureSuccessAsync(response, cancellationToken);
        }
        finally
        {
            if (buffered is not null)
            {
                await buffered.DisposeAsync();
            }
        }
    }

    /// <inheritdoc />
    public async Task<Stream?> OpenAsync(string key, CancellationToken cancellationToken)
    {
        var response = await SendAsync(HttpMethod.Get, PathOf(key), content: null, cancellationToken);
        try
        {
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                response.Dispose();
                return null;
            }

            await EnsureSuccessAsync(response, cancellationToken);

            // Disposing the stream releases the connection of the response it belongs to.
            return await response.Content.ReadAsStreamAsync(cancellationToken);
        }
        catch
        {
            response.Dispose();
            throw;
        }
    }

    /// <inheritdoc />
    public async Task DeleteAsync(string key, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(HttpMethod.Delete, PathOf(key), content: null, cancellationToken);
        if (response.StatusCode != HttpStatusCode.NotFound)
        {
            await EnsureSuccessAsync(response, cancellationToken);
        }
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<StoredAttachmentFile> ListAsync(
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        string? continuationToken = null;
        do
        {
            // Query parameters in alphabetical order, as the signature requires.
            var query = new StringBuilder("?");
            if (continuationToken is not null)
            {
                query.Append("continuation-token=").Append(Uri.EscapeDataString(continuationToken)).Append('&');
            }

            query.Append(CultureInfo.InvariantCulture, $"list-type=2&max-keys={PageSize}&prefix=")
                .Append(Uri.EscapeDataString(KeyPrefix));

            XElement page;
            using (var response = await SendAsync(HttpMethod.Get, query.ToString(), content: null, cancellationToken))
            {
                await EnsureSuccessAsync(response, cancellationToken);
                await using var body = await response.Content.ReadAsStreamAsync(cancellationToken);
                page = (await XDocument.LoadAsync(body, LoadOptions.None, cancellationToken)).Root
                    ?? throw new InvalidOperationException("The attachment store answered a listing with no content.");
            }

            foreach (var file in page.Elements().Where(e => e.Name.LocalName == "Contents"))
            {
                var key = Child(file, "Key");
                var lastModified = Child(file, "LastModified");
                if (AttachmentKey.IsValid(key) && lastModified is not null)
                {
                    yield return new StoredAttachmentFile(
                        key!,
                        DateTimeOffset.Parse(lastModified, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal));
                }
            }

            continuationToken = Child(page, "IsTruncated") == "true" ? Child(page, "NextContinuationToken") : null;
        }
        while (continuationToken is not null);
    }

    /// <summary>
    /// Sends a signed request to the bucket. <paramref name="pathAndQuery"/> follows the bucket address: empty
    /// for the bucket itself, <c>/key</c> for a file, <c>?query</c> for a listing.
    /// </summary>
    internal async Task<HttpResponseMessage> SendAsync(
        HttpMethod method, string pathAndQuery, Stream? content, CancellationToken cancellationToken)
    {
        // The request is not disposed: disposing it would dispose the caller's stream with it.
        var request = new HttpRequestMessage(method, _bucketAddress + pathAndQuery);
        var payloadHash = EmptyPayloadHash;
        if (content is not null)
        {
            var start = content.Position;
            payloadHash = Convert.ToHexStringLower(await SHA256.HashDataAsync(content, cancellationToken));
            content.Position = start;
            request.Content = new StreamContent(content);
        }

        Sign(request, payloadHash);
        return await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
    }

    private void Sign(HttpRequestMessage request, string payloadHash)
    {
        var uri = request.RequestUri!;
        var now = _clock.UtcNow;
        var timestamp = now.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
        var day = now.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var scope = $"{day}/{_options.Region}/{Service}/aws4_request";

        request.Headers.Host = uri.Authority;
        request.Headers.TryAddWithoutValidation("x-amz-content-sha256", payloadHash);
        request.Headers.TryAddWithoutValidation("x-amz-date", timestamp);

        var canonicalRequest = string.Join(
            '\n',
            request.Method.Method,
            uri.AbsolutePath,
            uri.Query.TrimStart('?'),
            $"host:{uri.Authority}",
            $"x-amz-content-sha256:{payloadHash}",
            $"x-amz-date:{timestamp}",
            string.Empty,
            SignedHeaders,
            payloadHash);
        var stringToSign = string.Join(
            '\n',
            Algorithm,
            timestamp,
            scope,
            Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(canonicalRequest))));

        var key = Encoding.UTF8.GetBytes("AWS4" + _options.SecretKey);
        foreach (var part in (string[])[day, _options.Region, Service, "aws4_request"])
        {
            key = HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(part));
        }

        var signature = Convert.ToHexStringLower(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(stringToSign)));
        request.Headers.TryAddWithoutValidation(
            "Authorization",
            $"{Algorithm} Credential={_options.AccessKey}/{scope}, SignedHeaders={SignedHeaders}, Signature={signature}");
    }

    private static string? Child(XElement parent, string name) =>
        parent.Elements().FirstOrDefault(e => e.Name.LocalName == name)?.Value;

    private static string PathOf(string key) =>
        AttachmentKey.IsValid(key) ? "/" + key : throw new ArgumentException("Not an attachment key.", nameof(key));

    private static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        throw new HttpRequestException(
            $"The attachment store answered {(int)response.StatusCode} to {response.RequestMessage?.Method} " +
            $"{response.RequestMessage?.RequestUri?.AbsolutePath}: {body[..Math.Min(body.Length, 500)]}",
            inner: null,
            response.StatusCode);
    }
}
