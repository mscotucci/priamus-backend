using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Priamus.Trips.IntegrationTesting;
using Priamus.Trips.Operations.Application.Abstractions;
using Priamus.Trips.Operations.Domain.Attachments;
using Priamus.Trips.Operations.Domain.Trips;
using Priamus.Trips.Operations.IntegrationTests.Infrastructure;
using Priamus.Trips.Operations.Persistence;
using Shouldly;
using Xunit;

namespace Priamus.Trips.Operations.IntegrationTests.Features.AddAttachment;

/// <summary>
/// Endpoint integration tests for <c>PUT /api/operations/driver/trips/{tripId}/attachments/{attachmentId}</c>,
/// with a clock fixed at 12:00 in Italy on 2026-06-15 and the test authentication scheme.
/// </summary>
public sealed class AddAttachmentEndpointTests : AttachmentEndpointTestBase
{
    public AddAttachmentEndpointTests(PostgresFixture fixture) : base(fixture) { }

    [Fact]
    public async Task Add_AJpegToATripInProgress_Returns201AndKeepsTheFileAndTheRowOfTheDriver()
    {
        // Arrange
        var tripId = await SeedInProgressAsync();
        var attachmentId = Guid.NewGuid();
        var body = Jpeg(500);
        await using var factory = CreateFactory();

        // Act
        var response = await DriverClient(factory).SendAsync(Put(tripId.Value, attachmentId, "DeliverySlip", body), Ct);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var dto = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        dto.GetProperty("id").GetGuid().ShouldBe(attachmentId);
        dto.GetProperty("fileKind").GetString().ShouldBe("Jpeg");
        (await StoredAsync(factory, tripId, attachmentId)).ShouldBe(body);
        var row = (await AttachmentsAsync()).ShouldHaveSingleItem();
        row.TripId.ShouldBe(tripId);
        row.Document.ShouldBe(TripDocument.DeliverySlip);
        row.FileKind.ShouldBe(AttachmentFileKind.Jpeg);
        row.SizeBytes.ShouldBe(body.Length);
        row.AddedAt.ShouldBe(NowUtc);
        row.AddedBy.ShouldBe(FakeCurrentUser.ActorId);
        row.RemovedAt.ShouldBeNull();
    }

    [Fact]
    public async Task Add_APdfToATripEndedSixDaysAgo_Returns201()
    {
        // Arrange
        var tripId = await SeedEndedAsync(daysAgo: 6);
        var attachmentId = Guid.NewGuid();
        var body = Pdf(300);
        await using var factory = CreateFactory();

        // Act
        var response = await DriverClient(factory).SendAsync(Put(tripId.Value, attachmentId, "WasteForm", body), Ct);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("fileKind").GetString().ShouldBe("Pdf");
        (await StoredAsync(factory, tripId, attachmentId)).ShouldBe(body);
    }

    [Theory]
    [InlineData("DeliveryNote")]
    [InlineData("WasteForm")]
    public async Task Add_ToAnOldEndedTripMissingARequiredDocument_Returns201WhicheverDocumentIsSent(string document)
    {
        // Arrange: ended 30 days ago, its contract required the DDT and nothing is attached.
        var tripId = await SeedEndedAsync(daysAgo: 30, required: ["DeliveryNote"]);
        var attachmentId = Guid.NewGuid();
        await using var factory = CreateFactory();

        // Act
        var response = await DriverClient(factory).SendAsync(Put(tripId.Value, attachmentId, document, Jpeg()), Ct);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await StoredAsync(factory, tripId, attachmentId)).ShouldNotBeNull();
    }

    [Theory]
    [InlineData("complete")]
    [InlineData("accepted")]
    [InlineData("anotherDriver")]
    public async Task Add_ToAnOldEndedTripThatIsNotAnOpenIssueOfTheDriver_Returns404AndKeepsNothing(string which)
    {
        // Arrange
        var tripId = which switch
        {
            "complete" => await SeedCompleteOldTripAsync(),
            "accepted" => await SeedEndedAsync(daysAgo: 30, required: ["DeliveryNote"], accepted: true),
            _ => await SeedEndedAsync(daysAgo: 30, required: ["DeliveryNote"], driverId: Guid.NewGuid()),
        };
        var attachmentCount = (await AttachmentsAsync()).Count;
        await using var factory = CreateFactory();

        // Act
        var response = await DriverClient(factory).SendAsync(Put(tripId.Value, Guid.NewGuid(), "WasteForm", Jpeg()), Ct);

        // Assert
        await response.ShouldBeProblemAsync(HttpStatusCode.NotFound, AttachmentErrors.NotFound, Ct);
        (await AttachmentsAsync()).Count.ShouldBe(attachmentCount);
    }

    [Fact]
    public async Task Add_TheLastMissingDocumentOfAnOldTrip_Returns201AndTheTripIsClosedToTheDriver()
    {
        // Arrange
        var tripId = await SeedEndedAsync(daysAgo: 30, required: ["DeliveryNote"]);
        await using var factory = CreateFactory();
        var driver = DriverClient(factory);

        // Act
        var first = await driver.SendAsync(Put(tripId.Value, Guid.NewGuid(), "DeliveryNote", Jpeg()), Ct);
        var next = await driver.SendAsync(Put(tripId.Value, Guid.NewGuid(), "DeliveryNote", Jpeg()), Ct);

        // Assert
        first.StatusCode.ShouldBe(HttpStatusCode.Created);
        await next.ShouldBeProblemAsync(HttpStatusCode.NotFound, AttachmentErrors.NotFound, Ct);
    }

    [Fact]
    public async Task Add_ToARecentTripWhoseMissingDocumentsWereAccepted_Returns201()
    {
        // Arrange
        var tripId = await SeedEndedAsync(daysAgo: 3, required: ["DeliveryNote"], accepted: true);
        await using var factory = CreateFactory();

        // Act
        var response = await DriverClient(factory).SendAsync(Put(tripId.Value, Guid.NewGuid(), "DeliveryNote", Jpeg()), Ct);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    /// <summary>An ended trip of 30 days ago that required the DDT and has it.</summary>
    private async Task<TripId> SeedCompleteOldTripAsync()
    {
        var tripId = await SeedEndedAsync(daysAgo: 30, required: ["DeliveryNote"]);
        await AttachAsync(tripId, TripDocument.DeliveryNote);
        return tripId;
    }

    [Theory]
    [InlineData("planned")]
    [InlineData("endedSevenDaysAgo")]
    [InlineData("anotherDriver")]
    [InlineData("deleted")]
    [InlineData("unknown")]
    public async Task Add_ToATripOutOfTheWindowOrNotTheDrivers_Returns404AndKeepsNothing(string which)
    {
        // Arrange
        var tripId = which switch
        {
            "planned" => await SeedPlannedAsync(),
            "endedSevenDaysAgo" => await SeedEndedAsync(daysAgo: 7),
            "anotherDriver" => await SeedInProgressAsync(driverId: Guid.NewGuid()),
            "deleted" => await SeedDeletedAsync(),
            _ => TripId.New(),
        };
        var attachmentId = Guid.NewGuid();
        await using var factory = CreateFactory();

        // Act
        var response = await DriverClient(factory).SendAsync(Put(tripId.Value, attachmentId, "DeliveryNote", Jpeg()), Ct);

        // Assert
        await response.ShouldBeProblemAsync(HttpStatusCode.NotFound, AttachmentErrors.NotFound, Ct);
        (await AttachmentsAsync()).ShouldBeEmpty();
        (await StoredAsync(factory, tripId, attachmentId)).ShouldBeNull();
    }

    [Theory]
    [InlineData("png", "image/png")]
    [InlineData("png", "image/jpeg")]
    [InlineData("text", "image/jpeg")]
    [InlineData("empty", "image/jpeg")]
    public async Task Add_AFileThatIsNeitherJpegNorPdf_Returns422WhateverItsDeclaredTypeAndKeepsNothing(
        string content, string declaredType)
    {
        // Arrange
        var tripId = await SeedInProgressAsync();
        var attachmentId = Guid.NewGuid();
        var body = content switch
        {
            "png" => Png(),
            "text" => "Questo non è un documento."u8.ToArray(),
            _ => [],
        };
        await using var factory = CreateFactory();

        // Act
        var response = await DriverClient(factory)
            .SendAsync(Put(tripId.Value, attachmentId, "DeliveryNote", body, declaredType), Ct);

        // Assert
        (await DetailOfAsync(response)).ShouldBe("Si possono allegare solo foto o PDF.");
        await response.ShouldBeProblemAsync(HttpStatusCode.UnprocessableEntity, AttachmentErrors.UnsupportedFile, Ct);
        (await AttachmentsAsync()).ShouldBeEmpty();
        (await StoredAsync(factory, tripId, attachmentId)).ShouldBeNull();
    }

    [Fact]
    public async Task Add_APdfDeclaredAsAJpeg_IsKeptAsAPdfBecauseTheFirstBytesDecide()
    {
        // Arrange
        var tripId = await SeedInProgressAsync();
        await using var factory = CreateFactory();

        // Act
        var response = await DriverClient(factory)
            .SendAsync(Put(tripId.Value, Guid.NewGuid(), "DeliveryNote", Pdf(), "image/jpeg"), Ct);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await AttachmentsAsync()).ShouldHaveSingleItem().FileKind.ShouldBe(AttachmentFileKind.Pdf);
    }

    [Fact]
    public async Task Add_AFileOverTheLimit_Returns422WithTheLimitInMegabytesAndKeepsNothing()
    {
        // Arrange
        var tripId = await SeedInProgressAsync();
        var attachmentId = Guid.NewGuid();
        await using var factory = CreateFactory(o => o.MaxFileBytes = 2 * 1024 * 1024);

        // Act
        var response = await DriverClient(factory)
            .SendAsync(Put(tripId.Value, attachmentId, "DeliveryNote", Jpeg(2 * 1024 * 1024 + 1)), Ct);

        // Assert
        (await DetailOfAsync(response)).ShouldBe("Il file è troppo grande: al massimo 2 MB.");
        await response.ShouldBeProblemAsync(HttpStatusCode.UnprocessableEntity, AttachmentErrors.TooLarge, Ct);
        (await AttachmentsAsync()).ShouldBeEmpty();
        (await StoredAsync(factory, tripId, attachmentId)).ShouldBeNull();
    }

    [Fact]
    public async Task Add_AFileOverTheLimitSentWithoutADeclaredLength_Returns422AndKeepsNothing()
    {
        // Arrange
        var tripId = await SeedInProgressAsync();
        var attachmentId = Guid.NewGuid();
        await using var factory = CreateFactory(o => o.MaxFileBytes = 1024);
        var request = new HttpRequestMessage(
            HttpMethod.Put, $"{UrlOf(tripId.Value, attachmentId)}?document=DeliveryNote")
        {
            Content = new UnknownLengthContent(Jpeg(1025)),
        };

        // Act
        var response = await DriverClient(factory).SendAsync(request, Ct);

        // Assert
        await response.ShouldBeProblemAsync(HttpStatusCode.UnprocessableEntity, AttachmentErrors.TooLarge, Ct);
        (await AttachmentsAsync()).ShouldBeEmpty();
        (await StoredAsync(factory, tripId, attachmentId)).ShouldBeNull();
    }

    [Fact]
    public async Task Add_AFileExactlyAtTheLimit_Returns201()
    {
        // Arrange
        var tripId = await SeedInProgressAsync();
        await using var factory = CreateFactory(o => o.MaxFileBytes = 1024);

        // Act
        var response = await DriverClient(factory)
            .SendAsync(Put(tripId.Value, Guid.NewGuid(), "DeliveryNote", Jpeg(1024)), Ct);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Add_ToATripThatHoldsTheMostFiles_Returns422WithTheNumberAndKeepsNothingMore()
    {
        // Arrange
        var tripId = await SeedInProgressAsync();
        await using var factory = CreateFactory(o => o.MaxPerTrip = 2);
        var client = DriverClient(factory);
        (await client.SendAsync(Put(tripId.Value, Guid.NewGuid(), "DeliveryNote", Jpeg()), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.Created);
        (await client.SendAsync(Put(tripId.Value, Guid.NewGuid(), "DeliverySlip", Pdf()), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.Created);
        var third = Guid.NewGuid();

        // Act
        var response = await client.SendAsync(Put(tripId.Value, third, "WasteForm", Jpeg()), Ct);

        // Assert
        (await DetailOfAsync(response)).ShouldBe("Hai raggiunto il massimo di 2 file per questo viaggio.");
        await response.ShouldBeProblemAsync(HttpStatusCode.UnprocessableEntity, AttachmentErrors.TooMany, Ct);
        (await AttachmentsAsync()).Count.ShouldBe(2);
        (await StoredAsync(factory, tripId, third)).ShouldBeNull();
    }

    [Fact]
    public async Task Add_AFileTheSameIdSentAgain_Returns200WithTheKeptAttachmentAndKeepsOne()
    {
        // Arrange
        var tripId = await SeedInProgressAsync();
        var attachmentId = Guid.NewGuid();
        var body = Jpeg(100);
        await using var factory = CreateFactory(o => o.MaxPerTrip = 1);
        var client = DriverClient(factory);
        var first = await client.SendAsync(Put(tripId.Value, attachmentId, "DeliveryNote", body), Ct);

        // Act
        var retry = await client.SendAsync(Put(tripId.Value, attachmentId, "DeliveryNote", body), Ct);

        // Assert
        first.StatusCode.ShouldBe(HttpStatusCode.Created);
        retry.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await retry.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetRawText()
            .ShouldBe((await first.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetRawText());
        (await AttachmentsAsync()).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Add_AnIdAlreadyKeptOnAnotherTrip_Returns404AndChangesNothing()
    {
        // Arrange
        var firstTrip = await SeedInProgressAsync();
        var secondTrip = await SeedEndedAsync(daysAgo: 1);
        var attachmentId = Guid.NewGuid();
        await using var factory = CreateFactory();
        var client = DriverClient(factory);
        (await client.SendAsync(Put(firstTrip.Value, attachmentId, "DeliveryNote", Jpeg()), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.Created);

        // Act
        var response = await client.SendAsync(Put(secondTrip.Value, attachmentId, "DeliveryNote", Pdf()), Ct);

        // Assert
        await response.ShouldBeProblemAsync(HttpStatusCode.NotFound, AttachmentErrors.NotFound, Ct);
        (await AttachmentsAsync()).ShouldHaveSingleItem().TripId.ShouldBe(firstTrip);
        (await StoredAsync(factory, secondTrip, attachmentId)).ShouldBeNull();
    }

    [Fact]
    public async Task Add_KeepsTheFileThroughTheStoreInterfaceUnderTheKeyTheBackendMakes()
    {
        // Arrange
        var tripId = await SeedInProgressAsync();
        var attachmentId = Guid.NewGuid();
        var body = Jpeg(80);
        var store = new InMemoryAttachmentStore();
        await using var factory = CreateFactory(
            configureServices: services =>
            {
                services.RemoveAll<IAttachmentStore>();
                services.AddSingleton<IAttachmentStore>(store);
            });

        // Act
        var response = await DriverClient(factory).SendAsync(Put(tripId.Value, attachmentId, "DeliveryNote", body), Ct);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var kept = store.Files.ShouldHaveSingleItem();
        kept.Key.ShouldBe(AttachmentKey.For(tripId, attachmentId));
        kept.Value.ShouldBe(body);
    }

    [Fact]
    public async Task Add_LeavesTheTripRowAsItWas()
    {
        // Arrange
        var tripId = await SeedInProgressAsync();
        var before = await TripAsync(tripId);
        await using var factory = CreateFactory();

        // Act
        var response = await DriverClient(factory)
            .SendAsync(Put(tripId.Value, Guid.NewGuid(), "DeliveryNote", Jpeg()), Ct);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var after = await TripAsync(tripId);
        after.Version.ShouldBe(before.Version);
        after.State.ShouldBe(before.State);
        after.Start.ShouldBe(before.Start);
    }

    [Theory]
    [InlineData("")]
    [InlineData("?document=Nope")]
    [InlineData("?document=9")]
    public async Task Add_WithoutAValidDocument_Returns400AndKeepsNothing(string query)
    {
        // Arrange
        var tripId = await SeedInProgressAsync();
        await using var factory = CreateFactory();
        var request = new HttpRequestMessage(HttpMethod.Put, UrlOf(tripId.Value, Guid.NewGuid()) + query)
        {
            Content = new ByteArrayContent(Jpeg()),
        };

        // Act
        var response = await DriverClient(factory).SendAsync(request, Ct);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await AttachmentsAsync()).ShouldBeEmpty();
        if (query == "?document=9")
        {
            (await DetailOfAsync(response)).ShouldBe("Documento non valido.");
        }
    }

    [Fact]
    public async Task Add_MoreOftenThanTheLimitPerMinute_Returns429ForTheNextOnesAndKeepsNothingMore()
    {
        // Arrange
        var tripId = await SeedInProgressAsync();
        await using var factory = CreateFactory(o => o.UploadsPerMinute = 2);
        var client = DriverClient(factory);

        // Act
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 3; i++)
        {
            var response = await client.SendAsync(Put(tripId.Value, Guid.NewGuid(), "DeliveryNote", Jpeg()), Ct);
            statuses.Add(response.StatusCode);
        }

        // Assert
        statuses.ShouldBe([HttpStatusCode.Created, HttpStatusCode.Created, HttpStatusCode.TooManyRequests]);
        (await AttachmentsAsync()).Count.ShouldBe(2);
    }

    [Fact]
    public async Task Add_WhenOneDriverIsLimited_AnotherDriverStillGets201()
    {
        // Arrange
        var otherDriverId = Guid.NewGuid();
        var tripId = await SeedInProgressAsync();
        var otherTripId = await SeedInProgressAsync(otherDriverId);
        await using var factory = CreateFactory(o => o.UploadsPerMinute = 1);
        var limited = DriverClient(factory);
        var other = new TestCaller(Guid.NewGuid(), "Driver", otherDriverId).ApplyTo(factory.CreateClient());
        (await limited.SendAsync(Put(tripId.Value, Guid.NewGuid(), "DeliveryNote", Jpeg()), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.Created);

        // Act
        var refused = await limited.SendAsync(Put(tripId.Value, Guid.NewGuid(), "DeliveryNote", Jpeg()), Ct);
        var allowed = await other.SendAsync(Put(otherTripId.Value, Guid.NewGuid(), "DeliveryNote", Jpeg()), Ct);

        // Assert
        refused.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        allowed.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Add_WhenTheSaveFailsForAnotherReason_DeletesTheFileAndTheRequestFails()
    {
        // Arrange
        var tripId = await SeedInProgressAsync();
        var attachmentId = Guid.NewGuid();
        await using var factory = CreateFactory(
            configureServices: services => services.ConfigureDbContext<OperationsDbContext>(o =>
                o.AddInterceptors(new CompetingSave(() => throw new InvalidOperationException("The save failed.")))));

        // Act
        var response = await DriverClient(factory)
            .SendAsync(Put(tripId.Value, attachmentId, "DeliveryNote", Jpeg()), Ct);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        (await AttachmentsAsync()).ShouldBeEmpty();
        (await StoredAsync(factory, tripId, attachmentId)).ShouldBeNull();
    }

    [Fact]
    public async Task Add_WhenTheSameIdIsSavedBetweenTheCheckAndTheSave_Returns200WithTheSavedRowAndKeepsTheFile()
    {
        // Arrange
        var tripId = await SeedInProgressAsync();
        var attachmentId = Guid.NewGuid();
        await using var factory = CreateFactory(
            configureServices: services => services.ConfigureDbContext<OperationsDbContext>(o =>
                o.AddInterceptors(new CompetingSave(async () =>
                {
                    await using var db = NewContext();
                    db.TripAttachments.Add(TripAttachment.Add(
                        new TripAttachmentId(attachmentId), tripId, TripDocument.DeliveryNote,
                        AttachmentFileKind.Pdf, 64, NowUtc, FakeCurrentUser.ActorId));
                    await db.SaveChangesAsync(Ct);
                }))));

        // Act
        var response = await DriverClient(factory)
            .SendAsync(Put(tripId.Value, attachmentId, "DeliveryNote", Jpeg()), Ct);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var dto = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        dto.GetProperty("id").GetGuid().ShouldBe(attachmentId);
        dto.GetProperty("fileKind").GetString().ShouldBe("Pdf");
        (await AttachmentsAsync()).ShouldHaveSingleItem();
        (await StoredAsync(factory, tripId, attachmentId)).ShouldNotBeNull();
    }

    [Fact]
    public async Task Add_WhenTheSaveIsCancelled_KeepsTheFileBecauseTheCommitMayHaveLanded()
    {
        // Arrange
        var tripId = await SeedInProgressAsync();
        var attachmentId = Guid.NewGuid();
        await using var factory = CreateFactory(
            configureServices: services => services.ConfigureDbContext<OperationsDbContext>(o =>
                o.AddInterceptors(new CompetingSave(() => throw new OperationCanceledException()))));

        // Act
        try
        {
            await DriverClient(factory).SendAsync(Put(tripId.Value, attachmentId, "DeliveryNote", Jpeg()), Ct);
        }
        catch (OperationCanceledException)
        {
            // The cancellation may reach the caller as an exception or as an error response.
        }

        // Assert
        (await StoredAsync(factory, tripId, attachmentId)).ShouldNotBeNull();
    }

    [Fact]
    public async Task Add_WhenTheSameIdIsSavedOnAnotherTripBetweenTheCheckAndTheSave_Returns404AndDeletesItsOwnFile()
    {
        // Arrange
        var thisTrip = await SeedInProgressAsync();
        var otherTrip = await SeedEndedAsync(daysAgo: 1);
        var attachmentId = Guid.NewGuid();
        await using var factory = CreateFactory(
            configureServices: services => services.ConfigureDbContext<OperationsDbContext>(o =>
                o.AddInterceptors(new CompetingSave(async () =>
                {
                    await using var db = NewContext();
                    db.TripAttachments.Add(TripAttachment.Add(
                        new TripAttachmentId(attachmentId), otherTrip, TripDocument.DeliveryNote,
                        AttachmentFileKind.Pdf, 64, NowUtc, FakeCurrentUser.ActorId));
                    await db.SaveChangesAsync(Ct);
                }))));

        // Act
        var response = await DriverClient(factory)
            .SendAsync(Put(thisTrip.Value, attachmentId, "DeliveryNote", Jpeg()), Ct);

        // Assert
        await response.ShouldBeProblemAsync(HttpStatusCode.NotFound, AttachmentErrors.NotFound, Ct);
        (await AttachmentsAsync()).ShouldHaveSingleItem().TripId.ShouldBe(otherTrip);
        (await StoredAsync(factory, thisTrip, attachmentId)).ShouldBeNull();
    }

    /// <summary>Runs <paramref name="beforeSave"/> once, just before the handler's attachment is written.</summary>
    private sealed class CompetingSave(Func<Task> beforeSave) : SaveChangesInterceptor
    {
        private bool _ran;

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (!_ran)
            {
                _ran = true;
                await beforeSave();
            }

            return result;
        }
    }

    /// <summary>A request body that does not know its length, so it is sent chunked.</summary>
    private sealed class UnknownLengthContent(byte[] bytes) : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
            stream.WriteAsync(bytes, 0, bytes.Length);

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }

    /// <summary>A store that keeps files in memory, to show the endpoint speaks to the interface only.</summary>
    private sealed class InMemoryAttachmentStore : IAttachmentStore
    {
        public Dictionary<string, byte[]> Files { get; } = [];

        public async Task PutAsync(string key, Stream content, CancellationToken cancellationToken)
        {
            using var copy = new MemoryStream();
            await content.CopyToAsync(copy, cancellationToken);
            Files[key] = copy.ToArray();
        }

        public Task<Stream?> OpenAsync(string key, CancellationToken cancellationToken) =>
            Task.FromResult<Stream?>(Files.TryGetValue(key, out var bytes) ? new MemoryStream(bytes) : null);

        public Task DeleteAsync(string key, CancellationToken cancellationToken)
        {
            Files.Remove(key);
            return Task.CompletedTask;
        }

        public IAsyncEnumerable<StoredAttachmentFile> ListAsync(CancellationToken cancellationToken) =>
            Files.Keys.Select(key => new StoredAttachmentFile(key, DateTimeOffset.MinValue)).ToAsyncEnumerable();
    }
}
