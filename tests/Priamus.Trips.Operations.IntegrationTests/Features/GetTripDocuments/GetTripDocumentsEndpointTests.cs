using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Priamus.Trips.IntegrationTesting;
using Priamus.Trips.Operations.Domain.Attachments;
using Priamus.Trips.Operations.Domain.Trips;
using Priamus.Trips.Operations.IntegrationTests.Infrastructure;
using Priamus.Trips.Operations.IntegrationTests.TestData;
using Priamus.Trips.Registry.Contracts;
using Shouldly;
using Xunit;

namespace Priamus.Trips.Operations.IntegrationTests.Features.GetTripDocuments;

/// <summary>
/// Endpoint integration tests for <c>GET /api/operations/driver/trips/{tripId}/documents</c>, with a clock fixed
/// at 12:00 in Italy on 2026-06-15 and the test authentication scheme. The attachments are added through the
/// add endpoint.
/// </summary>
public sealed class GetTripDocumentsEndpointTests : AttachmentEndpointTestBase
{
    private readonly FakeTripRegistry _documentsRegistry = new();
    private readonly TripCustomer _customer = new(Guid.NewGuid(), "Alfa SRL", "00000000001");
    private readonly TripVehicle _tractor = new(Guid.NewGuid(), "AA111AA", "Iveco Stralis", TripVehicleKind.Tractor, true);

    public GetTripDocumentsEndpointTests(PostgresFixture fixture) : base(fixture)
    {
        _documentsRegistry.Customers.Add(_customer);
        _documentsRegistry.Vehicles.Add(_tractor);
    }

    private static string DocumentsUrl(Guid tripId) => $"/api/operations/driver/trips/{tripId}/documents";

    private WebApplicationFactory<Program> CreateDocumentsFactory() =>
        CreateFactory(configureServices: services =>
        {
            services.RemoveAll<ITripRegistry>();
            services.AddSingleton<ITripRegistry>(_documentsRegistry);
        });

    private Task<TripId> SeedTripInProgressAsync(DateOnly? day = null) =>
        SaveAsync(TripSeeder.BuildInProgress(
            TripId.New(), DriverId, _customer.Id, _tractor.Id, null, null, null, day ?? Today,
            new TimeOnly(9, 0), NowUtc, FakeCurrentUser.ActorId));

    private Task<TripId> SeedTripEndedAsync(
        int daysAgo, string[] savedRequiredDocuments, bool accepted = false, Guid? driverId = null)
    {
        var trip = TripSeeder.Build(
            TripId.New(), driverId ?? DriverId, _customer.Id, _tractor.Id, null, null, null, Today.AddDays(-daysAgo),
            new TimeOnly(8, 30), new TimeOnly(10, 0), null, null,
            TripSeeder.Priced(Priamus.Trips.Registry.Contracts.TripMeasureKind.StartAndEnd, 100m) with { RequiredDocuments = savedRequiredDocuments },
            number: 7, NowUtc, FakeCurrentUser.ActorId);
        if (accepted)
        {
            trip.AcceptIssue("Not coming.", NowUtc, FakeCurrentUser.ActorId, new HashSet<TripDocument>())
                .IsSuccess.ShouldBeTrue();
        }

        return SaveAsync(trip);
    }

    private static async Task<List<JsonElement>> DocumentsOfAsync(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        return [.. body.GetProperty("documents").EnumerateArray()];
    }

    private static List<string?> NamesOf(List<JsonElement> documents) =>
        [.. documents.Select(d => d.GetProperty("document").GetString())];

    private static List<bool> RequiredOf(List<JsonElement> documents) =>
        [.. documents.Select(d => d.GetProperty("required").GetBoolean())];

    private static async Task AddAsync(HttpClient client, TripId tripId, Guid attachmentId, string document, byte[] body) =>
        (await client.SendAsync(Put(tripId.Value, attachmentId, document, body), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.Created);

    [Fact]
    public async Task Get_ATripInProgress_ListsTheThreeDocumentsRequiredFirstAndNeverTheDailySummary()
    {
        // Arrange
        _documentsRegistry.RequiredDocuments[(_customer.Id, Today)] = ["WasteForm", "DailySummary"];
        var tripId = await SeedTripInProgressAsync();
        await using var factory = CreateDocumentsFactory();

        // Act
        var documents = await DocumentsOfAsync(await DriverClient(factory).GetAsync(DocumentsUrl(tripId.Value), Ct));

        // Assert
        NamesOf(documents).ShouldBe(["WasteForm", "DeliveryNote", "DeliverySlip"]);
        RequiredOf(documents).ShouldBe([true, false, false]);
    }

    [Fact]
    public async Task Get_ATripWithNothingRequired_ListsTheThreeDocumentsInTheirOrderAllNotRequired()
    {
        // Arrange
        var tripId = await SeedTripInProgressAsync();
        await using var factory = CreateDocumentsFactory();

        // Act
        var documents = await DocumentsOfAsync(await DriverClient(factory).GetAsync(DocumentsUrl(tripId.Value), Ct));

        // Assert
        NamesOf(documents).ShouldBe(["DeliveryNote", "DeliverySlip", "WasteForm"]);
        RequiredOf(documents).ShouldBe([false, false, false]);
    }

    [Fact]
    public async Task Get_ATripInProgress_ReadsTheContractOfTheDayOfTheTrip()
    {
        // Arrange: the contract in force changes from one day to the next; the trip is of yesterday.
        _documentsRegistry.RequiredDocuments[(_customer.Id, Today)] = ["WasteForm"];
        _documentsRegistry.RequiredDocuments[(_customer.Id, Today.AddDays(-1))] = ["DeliverySlip"];
        var tripId = await SeedTripInProgressAsync(Today.AddDays(-1));
        await using var factory = CreateDocumentsFactory();

        // Act
        var documents = await DocumentsOfAsync(await DriverClient(factory).GetAsync(DocumentsUrl(tripId.Value), Ct));

        // Assert
        NamesOf(documents).ShouldBe(["DeliverySlip", "DeliveryNote", "WasteForm"]);
        RequiredOf(documents).ShouldBe([true, false, false]);
    }

    [Fact]
    public async Task Get_AnEndedTrip_ReadsTheDocumentsSavedWhenItEndedWhateverTheContractSaysNow()
    {
        // Arrange
        var tripId = await SeedTripEndedAsync(daysAgo: 2, ["DeliveryNote", "DailySummary"]);
        _documentsRegistry.RequiredDocuments[(_customer.Id, Today.AddDays(-2))] = ["WasteForm"];
        await using var factory = CreateDocumentsFactory();

        // Act
        var documents = await DocumentsOfAsync(await DriverClient(factory).GetAsync(DocumentsUrl(tripId.Value), Ct));

        // Assert
        NamesOf(documents).ShouldBe(["DeliveryNote", "DeliverySlip", "WasteForm"]);
        RequiredOf(documents).ShouldBe([true, false, false]);
    }

    [Fact]
    public async Task Get_ListsEveryFileOfADocumentAndNoneRemoved()
    {
        // Arrange: a DDT of two pages (a photo and a PDF), a bolla with one photo that is then removed.
        var tripId = await SeedTripInProgressAsync();
        // The ids sort the other way round than the moments, so only the moment can give the order.
        var firstPage = Guid.Parse("ffffffff-0000-0000-0000-000000000001");
        var secondPage = Guid.Parse("00000000-0000-0000-0000-000000000002");
        var removed = Guid.NewGuid();
        await using var factory = CreateDocumentsFactory();
        var client = DriverClient(factory);
        await using (var db = NewContext())
        {
            db.TripAttachments.Add(TripAttachment.Add(
                new TripAttachmentId(secondPage), tripId, TripDocument.DeliveryNote, AttachmentFileKind.Pdf, 64,
                NowUtc.AddMinutes(-1), FakeCurrentUser.ActorId));
            db.TripAttachments.Add(TripAttachment.Add(
                new TripAttachmentId(firstPage), tripId, TripDocument.DeliveryNote, AttachmentFileKind.Jpeg, 64,
                NowUtc.AddMinutes(-2), FakeCurrentUser.ActorId));
            await db.SaveChangesAsync(Ct);
        }

        await AddAsync(client, tripId, removed, "DeliverySlip", Jpeg());
        (await client.DeleteAsync(UrlOf(tripId.Value, removed), Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // Act
        var documents = await DocumentsOfAsync(await client.GetAsync(DocumentsUrl(tripId.Value), Ct));

        // Assert
        var deliveryNote = documents[0].GetProperty("attachments").EnumerateArray().ToList();
        deliveryNote.Select(a => a.GetProperty("id").GetGuid()).ShouldBe([firstPage, secondPage]);
        deliveryNote.Select(a => a.GetProperty("fileKind").GetString()).ShouldBe(["Jpeg", "Pdf"]);
        deliveryNote[0].GetProperty("addedAt").GetDateTime().ShouldBe(NowUtc.AddMinutes(-2));
        documents[1].GetProperty("attachments").GetArrayLength().ShouldBe(0);
        documents[2].GetProperty("attachments").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task Get_ATripEndedSixDaysAgo_IsReadable()
    {
        // Arrange
        var tripId = await SeedTripEndedAsync(daysAgo: 6, []);
        await using var factory = CreateDocumentsFactory();

        // Act
        var response = await DriverClient(factory).GetAsync(DocumentsUrl(tripId.Value), Ct);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("unknown")]
    [InlineData("planned")]
    [InlineData("endedSevenDaysAgo")]
    [InlineData("anotherDriver")]
    [InlineData("deleted")]
    public async Task Get_ATripThatIsNotTheDriversOrOutOfTheWindow_Returns404AsAnUnknownOne(string kind)
    {
        // Arrange
        var tripId = kind switch
        {
            "planned" => await SeedPlannedAsync(),
            "endedSevenDaysAgo" => await SeedTripEndedAsync(daysAgo: 7, []),
            "anotherDriver" => await SeedInProgressAsync(driverId: Guid.NewGuid()),
            "deleted" => await SeedDeletedAsync(),
            _ => TripId.New(),
        };
        await using var factory = CreateDocumentsFactory();

        // Act
        var response = await DriverClient(factory).GetAsync(DocumentsUrl(tripId.Value), Ct);

        // Assert
        await response.ShouldBeProblemAsync(HttpStatusCode.NotFound, AttachmentErrors.NotFound, Ct);
    }

    [Fact]
    public async Task Get_AnOldEndedTripMissingARequiredDocument_Returns200WithItsDocuments()
    {
        // Arrange
        var tripId = await SeedTripEndedAsync(daysAgo: 30, ["DeliveryNote", "WasteForm"]);
        await AttachAsync(tripId, TripDocument.WasteForm);
        await using var factory = CreateDocumentsFactory();

        // Act
        var documents = await DocumentsOfAsync(await DriverClient(factory).GetAsync(DocumentsUrl(tripId.Value), Ct));

        // Assert
        NamesOf(documents).ShouldBe(["DeliveryNote", "WasteForm", "DeliverySlip"]);
        documents.Select(d => d.GetProperty("attachments").GetArrayLength()).ShouldBe([0, 1, 0]);
    }

    [Theory]
    [InlineData("complete")]
    [InlineData("accepted")]
    [InlineData("anotherDriver")]
    public async Task Get_AnOldEndedTripThatIsNotAnOpenIssueOfTheDriver_Returns404AsAnUnknownOne(string which)
    {
        // Arrange
        var tripId = which switch
        {
            "accepted" => await SeedTripEndedAsync(daysAgo: 30, ["DeliveryNote"], accepted: true),
            "anotherDriver" => await SeedTripEndedAsync(daysAgo: 30, ["DeliveryNote"], driverId: Guid.NewGuid()),
            _ => await SeedTripEndedAsync(daysAgo: 30, ["DeliveryNote"]),
        };
        if (which == "complete")
        {
            await AttachAsync(tripId, TripDocument.DeliveryNote);
        }

        await using var factory = CreateDocumentsFactory();

        // Act
        var response = await DriverClient(factory).GetAsync(DocumentsUrl(tripId.Value), Ct);

        // Assert
        await response.ShouldBeProblemAsync(HttpStatusCode.NotFound, AttachmentErrors.NotFound, Ct);
    }

    [Fact]
    public async Task Get_AnOldTripOnceItsLastMissingDocumentIsAttached_ReturnsFrom200To404()
    {
        // Arrange
        var tripId = await SeedTripEndedAsync(daysAgo: 30, ["DeliveryNote"]);
        await using var factory = CreateDocumentsFactory();
        var driver = DriverClient(factory);

        // Act
        var before = await driver.GetAsync(DocumentsUrl(tripId.Value), Ct);
        await AttachAsync(tripId, TripDocument.DeliveryNote);
        var after = await driver.GetAsync(DocumentsUrl(tripId.Value), Ct);

        // Assert
        before.StatusCode.ShouldBe(HttpStatusCode.OK);
        await after.ShouldBeProblemAsync(HttpStatusCode.NotFound, AttachmentErrors.NotFound, Ct);
    }

    [Fact]
    public async Task Get_ARecentTripWhoseMissingDocumentsWereAccepted_Returns200()
    {
        // Arrange
        var tripId = await SeedTripEndedAsync(daysAgo: 3, ["DeliveryNote"], accepted: true);
        await using var factory = CreateDocumentsFactory();

        // Act
        var response = await DriverClient(factory).GetAsync(DocumentsUrl(tripId.Value), Ct);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Get_CarriesTheNamesOfTheRequiredDocumentsAndNothingElseOfTheContract()
    {
        // Arrange
        _documentsRegistry.RequiredDocuments[(_customer.Id, Today)] = ["DeliveryNote"];
        var tripId = await SeedTripInProgressAsync();
        await using var factory = CreateDocumentsFactory();

        // Act
        var response = await DriverClient(factory).GetAsync(DocumentsUrl(tripId.Value), Ct);

        // Assert
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        body.EnumerateObject().Select(p => p.Name).ShouldBe(["trip", "documents"], ignoreOrder: true);
        body.GetProperty("documents")[0].EnumerateObject().Select(p => p.Name)
            .ShouldBe(["document", "required", "attachments"], ignoreOrder: true);
    }
}
