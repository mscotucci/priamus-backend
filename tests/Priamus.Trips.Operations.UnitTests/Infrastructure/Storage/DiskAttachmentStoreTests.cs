using System.Text;
using Priamus.Trips.Operations.Application.Abstractions;
using Priamus.Trips.Operations.Domain.Attachments;
using Priamus.Trips.Operations.Domain.Trips;
using Priamus.Trips.Operations.Infrastructure.Storage;
using Shouldly;
using Xunit;

namespace Priamus.Trips.Operations.UnitTests.Infrastructure.Storage;

public sealed class DiskAttachmentStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "priamus-store-tests", Guid.NewGuid().ToString("N"));
    private readonly IAttachmentStore _store;

    public DiskAttachmentStoreTests() => _store = new DiskAttachmentStore(_root);

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private static string NewKey() => AttachmentKey.For(TripId.New(), Guid.NewGuid());

    private static MemoryStream Bytes(string text) => new(Encoding.UTF8.GetBytes(text));

    private static async Task<string> ReadAsync(Stream stream)
    {
        await using (stream)
        {
            using var reader = new StreamReader(stream, Encoding.UTF8);
            return await reader.ReadToEndAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task PutThenOpen_ReturnsTheSameBytes()
    {
        var key = NewKey();

        await _store.PutAsync(key, Bytes("file content"), TestContext.Current.CancellationToken);

        var opened = await _store.OpenAsync(key, TestContext.Current.CancellationToken);
        opened.ShouldNotBeNull();
        (await ReadAsync(opened)).ShouldBe("file content");
    }

    [Fact]
    public async Task Put_LeavesNoTemporaryFileBehind()
    {
        await _store.PutAsync(NewKey(), Bytes("x"), TestContext.Current.CancellationToken);

        Directory.GetFiles(_root, "*", SearchOption.AllDirectories).ShouldAllBe(f => !f.EndsWith(".tmp"));
        Directory.GetFiles(_root, "*", SearchOption.AllDirectories).Length.ShouldBe(1);
    }

    [Fact]
    public async Task Put_UnderAKeyInUse_ReplacesTheFile()
    {
        var key = NewKey();
        await _store.PutAsync(key, Bytes("first"), TestContext.Current.CancellationToken);

        await _store.PutAsync(key, Bytes("second"), TestContext.Current.CancellationToken);

        (await ReadAsync((await _store.OpenAsync(key, TestContext.Current.CancellationToken))!)).ShouldBe("second");
    }

    [Fact]
    public async Task Open_AMissingKey_ReturnsNull()
    {
        (await _store.OpenAsync(NewKey(), TestContext.Current.CancellationToken)).ShouldBeNull();
    }

    [Fact]
    public async Task Delete_RemovesTheFile()
    {
        var key = NewKey();
        await _store.PutAsync(key, Bytes("x"), TestContext.Current.CancellationToken);

        await _store.DeleteAsync(key, TestContext.Current.CancellationToken);

        (await _store.OpenAsync(key, TestContext.Current.CancellationToken)).ShouldBeNull();
    }

    [Fact]
    public async Task Delete_AMissingKey_DoesNothing()
    {
        await Should.NotThrowAsync(() => _store.DeleteAsync(NewKey(), TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("../outside")]
    [InlineData("trips/../../outside")]
    [InlineData("/etc/passwd")]
    [InlineData(@"C:\Windows\win.ini")]
    [InlineData("other/11111111222233334444555555555555/aaaaaaaabbbbccccddddeeeeeeeeeeee")]
    public async Task EveryOperation_AKeyThatIsNotAnAttachmentKey_IsRefused(string key)
    {
        var cancellation = TestContext.Current.CancellationToken;

        await Should.ThrowAsync<ArgumentException>(() => _store.PutAsync(key, Bytes("x"), cancellation));
        await Should.ThrowAsync<ArgumentException>(() => _store.OpenAsync(key, cancellation));
        await Should.ThrowAsync<ArgumentException>(() => _store.DeleteAsync(key, cancellation));
        Directory.Exists(_root).ShouldBeFalse();
    }

    [Fact]
    public async Task AStoreAtADriveRoot_AcceptsAKeyBelowItAndStillRefusesAnythingElse()
    {
        // Only reads and deletes of a file that is not there: nothing is written to the drive root.
        var driveRoot = Path.GetPathRoot(Path.GetTempPath())!;
        IAttachmentStore store = new DiskAttachmentStore(driveRoot);
        var key = NewKey();

        (await store.OpenAsync(key, TestContext.Current.CancellationToken)).ShouldBeNull();
        await store.DeleteAsync(key, TestContext.Current.CancellationToken);
        await Should.ThrowAsync<ArgumentException>(
            () => store.OpenAsync("../outside", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ARootWrittenWithATrailingSeparator_BehavesAsTheSameRootWithout()
    {
        IAttachmentStore store = new DiskAttachmentStore(_root + Path.DirectorySeparatorChar);
        var key = NewKey();

        await store.PutAsync(key, Bytes("x"), TestContext.Current.CancellationToken);

        (await ReadAsync((await _store.OpenAsync(key, TestContext.Current.CancellationToken))!)).ShouldBe("x");
    }

    [Fact]
    public async Task List_ReturnsEveryFileUnderAnAttachmentKey_WithWhenItWasWritten()
    {
        var before = DateTimeOffset.UtcNow.AddMinutes(-1);
        var first = NewKey();
        var second = NewKey();
        await _store.PutAsync(first, Bytes("x"), TestContext.Current.CancellationToken);
        await _store.PutAsync(second, Bytes("y"), TestContext.Current.CancellationToken);
        File.WriteAllText(Path.Combine(_root, "trips", "not-an-attachment.txt"), "x");

        var listed = await _store.ListAsync(TestContext.Current.CancellationToken)
            .ToListAsync(TestContext.Current.CancellationToken);

        listed.Select(file => file.Key).ShouldBe([first, second], ignoreOrder: true);
        listed.ShouldAllBe(file => file.LastModified > before);
    }

    [Fact]
    public async Task List_AStoreNeverWritten_IsEmpty()
    {
        (await _store.ListAsync(TestContext.Current.CancellationToken)
            .ToListAsync(TestContext.Current.CancellationToken)).ShouldBeEmpty();
    }

    [Fact]
    public async Task List_AllowsDeletingWhileGoingThroughTheFiles()
    {
        for (var i = 0; i < 3; i++)
        {
            await _store.PutAsync(NewKey(), Bytes("x"), TestContext.Current.CancellationToken);
        }

        await foreach (var file in _store.ListAsync(TestContext.Current.CancellationToken))
        {
            await _store.DeleteAsync(file.Key, TestContext.Current.CancellationToken);
        }

        (await _store.ListAsync(TestContext.Current.CancellationToken)
            .ToListAsync(TestContext.Current.CancellationToken)).ShouldBeEmpty();
    }
}
