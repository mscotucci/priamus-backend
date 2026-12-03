using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Priamus.Trips.IntegrationTesting;
using Priamus.Trips.Operations.Domain.Attachments;
using Priamus.Trips.Operations.Domain.Trips;
using Priamus.Trips.Operations.IntegrationTests.Infrastructure;
using Priamus.Trips.Operations.Persistence;
using Shouldly;
using Xunit;

namespace Priamus.Trips.Operations.IntegrationTests.Features.RemoveAttachment;

/// <summary>
/// Endpoint integration tests for <c>DELETE /api/operations/driver/trips/{tripId}/attachments/{attachmentId}</c>,
/// with a clock fixed at 12:00 in Italy on 2026-06-15 and the test authentication scheme. The attachments are
/// added through the add endpoint.
/// </summary>
public sealed class RemoveAttachmentEndpointTests : AttachmentEndpointTestBase
{
    public RemoveAttachmentEndpointTests(PostgresFixture fixture) : base(fixture) { }

    [Fact]
    public async Task Remove_AnAttachment_Returns204AndKeepsTheRowAndTheFileMarkedWithWhenAndByWhom()
    {
        // Arrange
        var tripId = await SeedInProgressAsync();
        var attachmentId = Guid.NewGuid();
        var body = Jpeg(200);
        await using var factory = CreateFactory();
        var client = DriverClient(factory);
        (await client.SendAsync(Put(tripId.Value, attachmentId, "DeliveryNote", body), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.Created);

        // Act
        var response = await client.DeleteAsync(UrlOf(tripId.Value, attachmentId), Ct);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var row = (await AttachmentsAsync()).ShouldHaveSingleItem();
        row.AddedAt.ShouldBe(NowUtc);
        row.AddedBy.ShouldBe(FakeCurrentUser.ActorId);
        row.RemovedAt.ShouldBe(NowUtc);
        row.RemovedBy.ShouldBe(FakeCurrentUser.ActorId);
        (await StoredAsync(factory, tripId, attachmentId)).ShouldBe(body);
    }

    [Fact]
    public async Task Remove_AnAttachmentAlreadyRemoved_Returns204AndKeepsTheFirstRemoval()
    {
        // Arrange
        var tripId = await SeedInProgressAsync();
        var attachmentId = Guid.NewGuid();
        await using var factory = CreateFactory();
        var client = DriverClient(factory);
        (await client.SendAsync(Put(tripId.Value, attachmentId, "DeliveryNote", Jpeg()), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.Created);
        (await client.DeleteAsync(UrlOf(tripId.Value, attachmentId), Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var afterFirst = (await AttachmentsAsync()).ShouldHaveSingleItem();

        // Act
        var response = await client.DeleteAsync(UrlOf(tripId.Value, attachmentId), Ct);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var row = (await AttachmentsAsync()).ShouldHaveSingleItem();
        row.RemovedAt.ShouldBe(afterFirst.RemovedAt);
        row.Version.ShouldBe(afterFirst.Version);
    }

    [Fact]
    public async Task Remove_AnAttachmentOfATripEndedSixDaysAgo_Returns204()
    {
        // Arrange
        var tripId = await SeedEndedAsync(daysAgo: 6);
        var attachmentId = Guid.NewGuid();
        await using var factory = CreateFactory();
        var client = DriverClient(factory);
        (await client.SendAsync(Put(tripId.Value, attachmentId, "WasteForm", Pdf()), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.Created);

        // Act
        var response = await client.DeleteAsync(UrlOf(tripId.Value, attachmentId), Ct);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await AttachmentsAsync()).ShouldHaveSingleItem().RemovedAt.ShouldBe(NowUtc);
    }

    [Fact]
    public async Task Remove_AnAttachment_FreesItsPlaceInTheTripsLimitAndItsIdCannotBeUsedAgain()
    {
        // Arrange
        var tripId = await SeedInProgressAsync();
        var removedId = Guid.NewGuid();
        await using var factory = CreateFactory(o => o.MaxPerTrip = 1);
        var client = DriverClient(factory);
        (await client.SendAsync(Put(tripId.Value, removedId, "DeliveryNote", Jpeg()), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.Created);
        (await client.DeleteAsync(UrlOf(tripId.Value, removedId), Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // Act
        var another = await client.SendAsync(Put(tripId.Value, Guid.NewGuid(), "DeliveryNote", Jpeg()), Ct);
        var again = await client.SendAsync(Put(tripId.Value, removedId, "DeliveryNote", Jpeg()), Ct);

        // Assert
        another.StatusCode.ShouldBe(HttpStatusCode.Created);
        await again.ShouldBeProblemAsync(HttpStatusCode.NotFound, AttachmentErrors.NotFound, Ct);
    }

    [Fact]
    public async Task Remove_FromAnOldEndedTripMissingARequiredDocument_Returns204AndMarksItRemoved()
    {
        // Arrange: ended 30 days ago, the DDT is required and missing, a waste form is attached.
        var tripId = await SeedEndedAsync(daysAgo: 30, required: ["DeliveryNote"]);
        var attachmentId = await AttachAsync(tripId, TripDocument.WasteForm);
        await using var factory = CreateFactory();

        // Act
        var response = await DriverClient(factory).DeleteAsync(UrlOf(tripId.Value, attachmentId), Ct);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await AttachmentsAsync()).ShouldHaveSingleItem().RemovedAt.ShouldNotBeNull();
    }

    [Theory]
    [InlineData("complete")]
    [InlineData("accepted")]
    [InlineData("anotherDriver")]
    public async Task Remove_FromAnOldEndedTripThatIsNotAnOpenIssueOfTheDriver_Returns404AndKeepsTheAttachment(string which)
    {
        // Arrange
        var tripId = which switch
        {
            "complete" => await SeedEndedAsync(daysAgo: 30, required: ["DeliveryNote"]),
            "accepted" => await SeedEndedAsync(daysAgo: 30, required: ["DeliveryNote"], accepted: true),
            _ => await SeedEndedAsync(daysAgo: 30, required: ["DeliveryNote"], driverId: Guid.NewGuid()),
        };
        var attachmentId = await AttachAsync(tripId, which == "complete" ? TripDocument.DeliveryNote : TripDocument.WasteForm);
        await using var factory = CreateFactory();

        // Act
        var response = await DriverClient(factory).DeleteAsync(UrlOf(tripId.Value, attachmentId), Ct);

        // Assert
        await response.ShouldBeProblemAsync(HttpStatusCode.NotFound, AttachmentErrors.NotFound, Ct);
        (await AttachmentsAsync()).ShouldHaveSingleItem().RemovedAt.ShouldBeNull();
    }

    [Fact]
    public async Task Remove_FromARecentTripWhoseMissingDocumentsWereAccepted_Returns204()
    {
        // Arrange
        var tripId = await SeedEndedAsync(daysAgo: 3, required: ["DeliveryNote"], accepted: true);
        var attachmentId = await AttachAsync(tripId, TripDocument.WasteForm);
        await using var factory = CreateFactory();

        // Act
        var response = await DriverClient(factory).DeleteAsync(UrlOf(tripId.Value, attachmentId), Ct);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await AttachmentsAsync()).ShouldHaveSingleItem().RemovedAt.ShouldNotBeNull();
    }

    [Theory]
    [InlineData("planned")]
    [InlineData("endedSevenDaysAgo")]
    [InlineData("anotherDriver")]
    [InlineData("deleted")]
    [InlineData("unknownTrip")]
    [InlineData("unknownAttachment")]
    public async Task Remove_OutOfTheWindowOrNotTheDriversOrUnknown_Returns404AndChangesNothing(string which)
    {
        // Arrange
        var driverTrip = await SeedInProgressAsync();
        var attachmentId = Guid.NewGuid();
        await using var factory = CreateFactory();
        var driver = DriverClient(factory);
        (await driver.SendAsync(Put(driverTrip.Value, attachmentId, "DeliveryNote", Jpeg()), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.Created);
        var (tripId, id) = which switch
        {
            "planned" => (await SeedPlannedAsync(), attachmentId),
            "endedSevenDaysAgo" => (await SeedEndedAsync(daysAgo: 7), attachmentId),
            "deleted" => (await SeedDeletedAsync(), attachmentId),
            "unknownTrip" => (TripId.New(), attachmentId),
            "unknownAttachment" => (driverTrip, Guid.NewGuid()),
            _ => (driverTrip, attachmentId),
        };
        var caller = which == "anotherDriver" ? DriverClient(factory, Guid.NewGuid()) : driver;

        // Act
        var response = await caller.DeleteAsync(UrlOf(tripId.Value, id), Ct);

        // Assert
        await response.ShouldBeProblemAsync(HttpStatusCode.NotFound, AttachmentErrors.NotFound, Ct);
        (await AttachmentsAsync()).ShouldHaveSingleItem().RemovedAt.ShouldBeNull();
    }

    [Fact]
    public async Task Remove_AnAttachmentThroughAnotherTripOfTheDriver_Returns404AndChangesNothing()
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
        var response = await client.DeleteAsync(UrlOf(secondTrip.Value, attachmentId), Ct);

        // Assert
        await response.ShouldBeProblemAsync(HttpStatusCode.NotFound, AttachmentErrors.NotFound, Ct);
        (await AttachmentsAsync()).ShouldHaveSingleItem().RemovedAt.ShouldBeNull();
    }

    [Fact]
    public async Task Remove_LeavesTheTripRowAsItWas()
    {
        // Arrange
        var tripId = await SeedInProgressAsync();
        var attachmentId = Guid.NewGuid();
        await using var factory = CreateFactory();
        var client = DriverClient(factory);
        (await client.SendAsync(Put(tripId.Value, attachmentId, "DeliveryNote", Jpeg()), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.Created);
        var before = await TripAsync(tripId);

        // Act
        var response = await client.DeleteAsync(UrlOf(tripId.Value, attachmentId), Ct);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await TripAsync(tripId)).Version.ShouldBe(before.Version);
    }

    [Fact]
    public async Task Remove_WhenACompetingRemovalSavesFirst_Returns204AndKeepsTheFirstRemoval()
    {
        // Arrange
        var tripId = await SeedInProgressAsync();
        var attachmentId = Guid.NewGuid();
        await SeedAttachmentAsync(tripId, attachmentId);
        var firstRemoval = NowUtc.AddMinutes(-5);
        await using var factory = CreateFactory(
            configureServices: services => services.ConfigureDbContext<OperationsDbContext>(o =>
                o.AddInterceptors(new CompetingSave(async () =>
                {
                    await using var db = NewContext();
                    var row = await db.TripAttachments.SingleAsync(a => a.Id == new TripAttachmentId(attachmentId), Ct);
                    row.Remove(firstRemoval, FakeCurrentUser.ActorId);
                    await db.SaveChangesAsync(Ct);
                }))));

        // Act
        var response = await DriverClient(factory).DeleteAsync(UrlOf(tripId.Value, attachmentId), Ct);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await AttachmentsAsync()).ShouldHaveSingleItem().RemovedAt.ShouldBe(firstRemoval);
    }

    [Fact]
    public async Task Remove_WhenTheRowChangedButIsNotRemoved_FailsInsteadOfAnsweringSuccess()
    {
        // Arrange
        var tripId = await SeedInProgressAsync();
        var attachmentId = Guid.NewGuid();
        await SeedAttachmentAsync(tripId, attachmentId);
        await using var factory = CreateFactory(
            configureServices: services => services.ConfigureDbContext<OperationsDbContext>(o =>
                o.AddInterceptors(new CompetingSave(async () =>
                {
                    await using var db = NewContext();
                    await db.Database.ExecuteSqlRawAsync(
                        "UPDATE operations.trip_attachments SET version = version + 1", Ct);
                }))));

        // Act
        var response = await DriverClient(factory).DeleteAsync(UrlOf(tripId.Value, attachmentId), Ct);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        (await AttachmentsAsync()).ShouldHaveSingleItem().RemovedAt.ShouldBeNull();
    }

    private async Task SeedAttachmentAsync(TripId tripId, Guid attachmentId)
    {
        await using var db = NewContext();
        db.TripAttachments.Add(TripAttachment.Add(
            new TripAttachmentId(attachmentId), tripId, TripDocument.DeliveryNote,
            AttachmentFileKind.Jpeg, 64, NowUtc, FakeCurrentUser.ActorId));
        await db.SaveChangesAsync(Ct);
    }

    /// <summary>Runs <paramref name="beforeSave"/> once, just before the handler's save.</summary>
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
}
