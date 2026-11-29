using System.Text;
using Priamus.Trips.Operations.Application.Abstractions;
using Priamus.Trips.Operations.Domain.Attachments;
using Priamus.Trips.Operations.Domain.Trips;
using Priamus.Trips.Operations.Infrastructure.Storage;
using Priamus.Trips.SharedKernel.Time;
using Shouldly;
using Xunit;

namespace Priamus.Trips.Operations.IntegrationTests.Infrastructure.Storage;

/// <summary>
/// The S3-compatible store against a real MinIO: every request is signed by the store and checked by the
/// server, so a test that passes proves the signature too.
/// </summary>
public sealed class S3AttachmentStoreTests : IClassFixture<MinioFixture>, IDisposable
{
    private readonly MinioFixture _minio;
    private readonly S3AttachmentStore _store;

    public S3AttachmentStoreTests(MinioFixture minio)
    {
        _minio = minio;
        _store = new S3AttachmentStore(minio.Options, new SystemClock());
    }

    public void Dispose() => _store.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string NewKey() => AttachmentKey.For(TripId.New(), Guid.NewGuid());

    private static MemoryStream Bytes(string text) => new(Encoding.UTF8.GetBytes(text));

    private static async Task<string> ReadAsync(Stream stream)
    {
        await using (stream)
        {
            using var reader = new StreamReader(stream, Encoding.UTF8);
            return await reader.ReadToEndAsync(Ct);
        }
    }

    [Fact]
    public async Task PutThenOpen_ReturnsTheSameBytes()
    {
        // Arrange
        var key = NewKey();

        // Act
        await _store.PutAsync(key, Bytes("file content"), Ct);

        // Assert
        var opened = await _store.OpenAsync(key, Ct);
        opened.ShouldNotBeNull();
        (await ReadAsync(opened)).ShouldBe("file content");
    }

    [Fact]
    public async Task Put_LeavesTheCallersStreamOpen()
    {
        // Arrange
        var content = Bytes("still mine");

        // Act
        await _store.PutAsync(NewKey(), content, Ct);

        // Assert
        content.CanRead.ShouldBeTrue();
    }

    [Fact]
    public async Task Put_AStreamThatCannotRewind_StoresItWhole()
    {
        // Arrange
        var key = NewKey();
        await using var forwardOnly = new ForwardOnlyStream(Encoding.UTF8.GetBytes("read once"));

        // Act
        await _store.PutAsync(key, forwardOnly, Ct);

        // Assert
        (await ReadAsync((await _store.OpenAsync(key, Ct))!)).ShouldBe("read once");
    }

    [Fact]
    public async Task Put_UnderAKeyInUse_ReplacesTheFile()
    {
        // Arrange
        var key = NewKey();
        await _store.PutAsync(key, Bytes("first"), Ct);

        // Act
        await _store.PutAsync(key, Bytes("second"), Ct);

        // Assert
        (await ReadAsync((await _store.OpenAsync(key, Ct))!)).ShouldBe("second");
    }

    [Fact]
    public async Task Open_AMissingKey_ReturnsNull()
    {
        // Act
        var opened = await _store.OpenAsync(NewKey(), Ct);

        // Assert
        opened.ShouldBeNull();
    }

    [Fact]
    public async Task Delete_RemovesTheFile()
    {
        // Arrange
        var key = NewKey();
        await _store.PutAsync(key, Bytes("x"), Ct);

        // Act
        await _store.DeleteAsync(key, Ct);

        // Assert
        (await _store.OpenAsync(key, Ct)).ShouldBeNull();
    }

    [Fact]
    public async Task Delete_AMissingKey_DoesNothing()
    {
        // Act and Assert
        await Should.NotThrowAsync(() => _store.DeleteAsync(NewKey(), Ct));
    }

    [Fact]
    public async Task List_ReturnsEveryFileAcrossPages_WithWhenItWasWritten()
    {
        // Arrange
        using var store = new S3AttachmentStore(_minio.Options, new SystemClock()) { PageSize = 2 };
        var before = DateTimeOffset.UtcNow.AddMinutes(-1);
        var keys = Enumerable.Range(0, 5).Select(_ => NewKey()).ToList();
        foreach (var key in keys)
        {
            await store.PutAsync(key, Bytes("x"), Ct);
        }

        // Act
        var listed = await store.ListAsync(Ct).ToListAsync(Ct);

        // Assert
        foreach (var key in keys)
        {
            listed.Count(file => file.Key == key).ShouldBe(1);
        }

        listed.Where(file => keys.Contains(file.Key)).ShouldAllBe(file => file.LastModified > before);
    }

    [Theory]
    [InlineData("../outside")]
    [InlineData("trips/../../outside")]
    [InlineData("other/11111111222233334444555555555555/aaaaaaaabbbbccccddddeeeeeeeeeeee")]
    [InlineData("trips/11111111222233334444555555555555/aaaaaaaabbbbccccddddeeeeeeeeeeee?versionId=1")]
    public async Task EveryOperation_AKeyThatIsNotAnAttachmentKey_IsRefused(string key)
    {
        // Act and Assert
        await Should.ThrowAsync<ArgumentException>(() => _store.PutAsync(key, Bytes("x"), Ct));
        await Should.ThrowAsync<ArgumentException>(() => _store.OpenAsync(key, Ct));
        await Should.ThrowAsync<ArgumentException>(() => _store.DeleteAsync(key, Ct));
    }

    [Fact]
    public async Task AWrongSecretKey_IsRefusedByTheServer_AndRaised()
    {
        // Arrange
        var options = new S3AttachmentStoreOptions
        {
            Endpoint = _minio.Options.Endpoint,
            Region = _minio.Options.Region,
            Bucket = _minio.Options.Bucket,
            AccessKey = _minio.Options.AccessKey,
            SecretKey = "not-the-secret-key",
        };
        using var store = new S3AttachmentStore(options, new SystemClock());

        // Act
        var failure = await Should.ThrowAsync<HttpRequestException>(() => store.PutAsync(NewKey(), Bytes("x"), Ct));

        // Assert
        failure.StatusCode.ShouldBe(System.Net.HttpStatusCode.Forbidden);
    }

    /// <summary>A stream that can only be read forward, like a request body.</summary>
    private sealed class ForwardOnlyStream(byte[] bytes) : Stream
    {
        private readonly MemoryStream _inner = new(bytes);

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, count);

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
