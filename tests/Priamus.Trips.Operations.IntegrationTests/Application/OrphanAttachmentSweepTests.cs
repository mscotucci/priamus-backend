using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Priamus.Trips.IntegrationTesting;
using Priamus.Trips.Operations.Application.Abstractions;
using Priamus.Trips.Operations.Application.Services;
using Priamus.Trips.Operations.Domain.Attachments;
using Priamus.Trips.Operations.Domain.Trips;
using Priamus.Trips.Operations.IntegrationTests.Infrastructure;
using Priamus.Trips.Operations.Persistence;
using Shouldly;
using Xunit;

namespace Priamus.Trips.Operations.IntegrationTests.Application;

/// <summary>
/// The sweep of files no attachment owns, on a real database and a store kept in memory whose files carry
/// the age the test gives them. The clock is fixed and the grace period is one day.
/// </summary>
public sealed class OrphanAttachmentSweepTests : AttachmentEndpointTestBase
{
    private static readonly DateTimeOffset Old = new(NowUtc.AddDays(-2), TimeSpan.Zero);
    private static readonly DateTimeOffset Recent = new(NowUtc.AddHours(-1), TimeSpan.Zero);

    private readonly AgedStore _store = new();

    public OrphanAttachmentSweepTests(PostgresFixture fixture) : base(fixture)
    {
    }

    private async Task<int> SweepAsync()
    {
        await using var db = NewContext();
        var sweep = new OrphanAttachmentSweep(
            db, _store, Options.Create(new AttachmentsOptions()), new FixedClockStub(NowUtc));
        return await sweep.RunAsync(Ct);
    }

    private async Task<Guid> SaveAttachmentAsync(TripId tripId, bool removed = false)
    {
        var id = Guid.NewGuid();
        await using var db = NewContext();
        var attachment = TripAttachment.Add(
            new TripAttachmentId(id), tripId, TripDocument.DeliveryNote, AttachmentFileKind.Jpeg, 64, NowUtc,
            FakeCurrentUser.ActorId);
        if (removed)
        {
            attachment.Remove(NowUtc, FakeCurrentUser.ActorId);
        }

        db.TripAttachments.Add(attachment);
        await db.SaveChangesAsync(Ct);
        return id;
    }

    [Fact]
    public async Task RunAsync_AnOldFileWithNoRow_IsDeleted()
    {
        // Arrange
        var key = AttachmentKey.For(TripId.New(), Guid.NewGuid());
        _store.Files[key] = Old;

        // Act
        var deleted = await SweepAsync();

        // Assert
        deleted.ShouldBe(1);
        _store.Files.ShouldNotContainKey(key);
    }

    [Fact]
    public async Task RunAsync_ARecentFileWithNoRow_IsLeftAlone()
    {
        // Arrange
        var key = AttachmentKey.For(TripId.New(), Guid.NewGuid());
        _store.Files[key] = Recent;

        // Act
        var deleted = await SweepAsync();

        // Assert
        deleted.ShouldBe(0);
        _store.Files.ShouldContainKey(key);
    }

    [Fact]
    public async Task RunAsync_TheFilesOfAnAttachmentAndOfARemovedOne_AreKept()
    {
        // Arrange
        var tripId = await SeedInProgressAsync();
        var kept = AttachmentKey.For(tripId, await SaveAttachmentAsync(tripId));
        var removed = AttachmentKey.For(tripId, await SaveAttachmentAsync(tripId, removed: true));
        _store.Files[kept] = Old;
        _store.Files[removed] = Old;

        // Act
        var deleted = await SweepAsync();

        // Assert
        deleted.ShouldBe(0);
        _store.Files.Keys.ShouldBe([kept, removed], ignoreOrder: true);
    }

    [Fact]
    public async Task RunAsync_AFileUnderAnotherTripThanItsAttachments_IsDeleted()
    {
        // Arrange
        var tripId = await SeedInProgressAsync();
        var attachmentId = await SaveAttachmentAsync(tripId);
        var owned = AttachmentKey.For(tripId, attachmentId);
        var stray = AttachmentKey.For(TripId.New(), attachmentId);
        _store.Files[owned] = Old;
        _store.Files[stray] = Old;

        // Act
        var deleted = await SweepAsync();

        // Assert
        deleted.ShouldBe(1);
        _store.Files.Keys.ShouldBe([owned]);
    }

    [Fact]
    public async Task RunAsync_MoreFilesThanOneBatch_DeletesEveryOrphan()
    {
        // Arrange
        var tripId = await SeedInProgressAsync();
        var owned = AttachmentKey.For(tripId, await SaveAttachmentAsync(tripId));
        _store.Files[owned] = Old;
        for (var i = 0; i < 450; i++)
        {
            _store.Files[AttachmentKey.For(TripId.New(), Guid.NewGuid())] = Old;
        }

        // Act
        var deleted = await SweepAsync();

        // Assert
        deleted.ShouldBe(450);
        _store.Files.Keys.ShouldBe([owned]);
    }

    /// <summary>A store that keeps only keys, each with the moment it was written.</summary>
    private sealed class AgedStore : IAttachmentStore
    {
        public Dictionary<string, DateTimeOffset> Files { get; } = [];

        public Task PutAsync(string key, Stream content, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<Stream?> OpenAsync(string key, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task DeleteAsync(string key, CancellationToken cancellationToken)
        {
            Files.Remove(key);
            return Task.CompletedTask;
        }

        public IAsyncEnumerable<StoredAttachmentFile> ListAsync(CancellationToken cancellationToken) =>
            Files.Select(file => new StoredAttachmentFile(file.Key, file.Value)).ToList().ToAsyncEnumerable();
    }
}
