using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Priamus.Trips.Identity.Contracts;
using Priamus.Trips.IntegrationTesting;
using Priamus.Trips.Operations.Domain.Attachments;
using Priamus.Trips.Operations.Domain.Issues;
using Priamus.Trips.Operations.Domain.Trips;
using Priamus.Trips.Operations.IntegrationTests.Infrastructure;
using Priamus.Trips.Operations.IntegrationTests.TestData;
using Priamus.Trips.Operations.Persistence;
using Priamus.Trips.Registry.Contracts;
using Priamus.Trips.SharedKernel.Time;
using Shouldly;
using Xunit;
using RegistryContracts = Priamus.Trips.Registry.Contracts;

namespace Priamus.Trips.Operations.IntegrationTests.Features.AcceptIssue;

/// <summary>
/// Endpoint integration tests for <c>POST /api/operations/backoffice/trips/{tripId}/issue-acceptance</c> and
/// for what <c>GET /api/operations/backoffice/trips/{tripId}</c> says of an acceptance, with the registry
/// replaced by <see cref="FakeTripRegistry"/>, the users by <see cref="FakeUserLookup"/>, a clock fixed at
/// 12:00 in Italy on 2026-06-15 and the test authentication scheme.
/// </summary>
public sealed class AcceptIssueEndpointTests : OperationsIntegrationTestBase
{
    private static readonly DateTime NowUtc = new(2026, 6, 15, 10, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly Today = new(2026, 6, 15);

    private readonly FakeTripRegistry _registry = new();
    private readonly FakeUserLookup _users = new();
    private readonly Guid _driverId = Guid.NewGuid();
    private readonly TripCustomer _customer = new(Guid.NewGuid(), "Rossi Trasporti Srl", "01234567890");
    private readonly TripVehicle _tractor = new(Guid.NewGuid(), "AA111AA", "Iveco Stralis", TripVehicleKind.Tractor, true);

    public AcceptIssueEndpointTests(PostgresFixture fixture) : base(fixture)
    {
        _registry.Customers.Add(_customer);
        _registry.Vehicles.Add(_tractor);
        _registry.Drivers[_driverId] = new TripDriver("Mario", "Rossi");
        _users.Accounts[FakeCurrentUser.ActorId.Value] =
            new UserAccount(FakeCurrentUser.ActorId.Value, "m.rossi", false, false);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string AcceptUrl(Guid tripId) => $"/api/operations/backoffice/trips/{tripId}/issue-acceptance";

    private static string DetailUrl(Guid tripId) => $"/api/operations/backoffice/trips/{tripId}";

    private WebApplicationFactory<Program> CreateFactory(Func<Task>? competingSave = null)
    {
        // One interceptor instance for the whole host: the competing request builds its own DbContext, and a
        // context with an interceptor of its own would send a competing request in turn.
        var interceptor = new CompetingSave(competingSave);
        return ApiFactory.Create(
            ConnectionString,
            services =>
            {
                services.RemoveAll<IClock>();
                services.AddSingleton<IClock>(new FixedClockStub(NowUtc));
                services.AddSingleton<ITripRegistry>(_registry);
                services.RemoveAll<IUserLookup>();
                services.AddSingleton<IUserLookup>(_users);
                services.ConfigureDbContext<OperationsDbContext>(o => o.AddInterceptors(interceptor));
            },
            useTestAuthentication: true);
    }

    private static HttpClient BackOfficeClient(WebApplicationFactory<Program> factory) =>
        TestCaller.WithRole("BackOffice").ApplyTo(factory.CreateClient());

    private OperationsDbContext NewContext() =>
        new(new DbContextOptionsBuilder<OperationsDbContext>().UseNpgsql(ConnectionString).Options);

    private async Task<Trip> TheTripAsync()
    {
        await using var db = NewContext();
        return await db.Trips.IgnoreQueryFilters().AsNoTracking().SingleAsync(Ct);
    }

    private async Task<Guid> SaveAsync(Trip trip)
    {
        await using var db = NewContext();
        db.Trips.Add(trip);
        await db.SaveChangesAsync(Ct);
        return trip.Id.Value;
    }

    /// <summary>An ended trip whose contract required the given documents.</summary>
    private Task<Guid> SeedEndedAsync(params string[] required) =>
        SaveAsync(TripSeeder.Build(
            TripId.New(), _driverId, _customer.Id, _tractor.Id, null, null, null,
            Today.AddDays(-1), new TimeOnly(8, 0), new TimeOnly(10, 0), null, null,
            TripSeeder.Priced(RegistryContracts.TripMeasureKind.StartAndEnd, total: 60m) with
            {
                RequiredDocuments = required,
            },
            42, NowUtc, FakeCurrentUser.ActorId));

    private async Task AttachAsync(Guid tripId, TripDocument document, bool removed = false)
    {
        await using var db = NewContext();
        var attachment = TripAttachment.Add(
            new TripAttachmentId(Guid.NewGuid()), new TripId(tripId), document, AttachmentFileKind.Jpeg, 64,
            NowUtc, FakeCurrentUser.ActorId);
        if (removed)
        {
            attachment.Remove(NowUtc, FakeCurrentUser.ActorId);
        }

        db.TripAttachments.Add(attachment);
        await db.SaveChangesAsync(Ct);
    }

    private static Task<HttpResponseMessage> AcceptAsync(HttpClient client, Guid tripId, string? reason) =>
        client.PostAsJsonAsync(AcceptUrl(tripId), new { reason }, Ct);

    private static async Task<JsonElement> DetailAsync(HttpClient client, Guid tripId)
    {
        var response = await client.GetAsync(DetailUrl(tripId), Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    private static string?[] MissingOf(JsonElement detail) =>
        [.. detail.GetProperty("missingDocuments").EnumerateArray().Select(d => d.GetString())];

    [Fact]
    public async Task Accept_AnOpenIssue_Returns204KeepsTheActOnTheTripAndTheDetailNamesTheUser()
    {
        // Arrange
        var id = await SeedEndedAsync("DeliveryNote", "WasteForm");
        await AttachAsync(id, TripDocument.DeliveryNote);
        await using var factory = CreateFactory();
        var client = BackOfficeClient(factory);

        // Act
        var response = await AcceptAsync(client, id, "  Il cliente non lo ha mai consegnato.  ");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var trip = await TheTripAsync();
        trip.IssueAcceptedAt.ShouldBe(NowUtc);
        trip.IssueAcceptedBy.ShouldBe(FakeCurrentUser.ActorId);
        trip.IssueAcceptanceReason.ShouldBe("Il cliente non lo ha mai consegnato.");
        var detail = await DetailAsync(client, id);
        var acceptance = detail.GetProperty("issueAcceptance");
        acceptance.GetProperty("acceptedBy").GetString().ShouldBe("m.rossi");
        acceptance.GetProperty("acceptedAt").GetDateTime().ShouldBe(NowUtc);
        acceptance.GetProperty("reason").GetString().ShouldBe("Il cliente non lo ha mai consegnato.");
        MissingOf(detail).ShouldBeEmpty();
    }

    [Fact]
    public async Task Accept_AsAdmin_Returns204()
    {
        // Arrange
        var id = await SeedEndedAsync("WasteForm");
        await using var factory = CreateFactory();

        // Act
        var response = await AcceptAsync(
            TestCaller.WithRole("Admin").ApplyTo(factory.CreateClient()), id, "Motivo");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await TheTripAsync()).IssueAcceptedAt.ShouldBe(NowUtc);
    }

    [Fact]
    public async Task Accept_AnOpenIssue_ChangesNothingElseOfTheTripButItsVersion()
    {
        // Arrange
        var id = await SeedEndedAsync("DeliveryNote", "WasteForm");
        var before = await TheTripAsync();
        await using var factory = CreateFactory();

        // Act
        var response = await AcceptAsync(BackOfficeClient(factory), id, "Motivo");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var after = await TheTripAsync();
        after.Number.ShouldBe(before.Number);
        after.Day.ShouldBe(before.Day);
        after.Start.ShouldBe(before.Start);
        after.End.ShouldBe(before.End);
        after.RequiredDocuments.ShouldBe(before.RequiredDocuments);
        after.Pricing!.Total.ShouldBe(before.Pricing!.Total);
        after.Version.ShouldBe(before.Version + 1);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Accept_WithNoReasonOrOneOfSpaces_Returns400AndSavesNothing(string? reason)
    {
        // Arrange
        var id = await SeedEndedAsync("WasteForm");
        await using var factory = CreateFactory();

        // Act
        var response = await AcceptAsync(BackOfficeClient(factory), id, reason);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await TheTripAsync()).IssueAcceptedAt.ShouldBeNull();
    }

    [Fact]
    public async Task Accept_WithAReasonOf201Characters_Returns400AndSavesNothing()
    {
        // Arrange
        var id = await SeedEndedAsync("WasteForm");
        await using var factory = CreateFactory();

        // Act
        var response = await AcceptAsync(BackOfficeClient(factory), id, new string('a', 201));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await TheTripAsync()).IssueAcceptedAt.ShouldBeNull();
    }

    [Fact]
    public async Task Accept_WithAReasonOf200Characters_Returns204AndKeepsItWhole()
    {
        // Arrange
        var id = await SeedEndedAsync("WasteForm");
        var reason = new string('a', 200);
        await using var factory = CreateFactory();

        // Act
        var response = await AcceptAsync(BackOfficeClient(factory), id, reason);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await TheTripAsync()).IssueAcceptanceReason.ShouldBe(reason);
    }

    [Fact]
    public async Task Accept_ATripAlreadyAccepted_Returns422AlreadyAcceptedAndKeepsTheFirstAcceptance()
    {
        // Arrange
        var id = await SeedEndedAsync("WasteForm");
        await using var factory = CreateFactory();
        var client = BackOfficeClient(factory);
        (await AcceptAsync(client, id, "Primo")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var versionAfterFirst = (await TheTripAsync()).Version;

        // Act
        var response = await AcceptAsync(client, id, "Secondo");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        body.GetProperty("errorCode").GetString().ShouldBe(IssueErrors.AlreadyAccepted.Code);
        body.GetProperty("detail").GetString().ShouldBe("I documenti mancanti sono già stati accettati.");
        var trip = await TheTripAsync();
        trip.IssueAcceptanceReason.ShouldBe("Primo");
        trip.Version.ShouldBe(versionAfterFirst);
    }

    [Fact]
    public async Task Accept_ATripWithNothingMissing_Returns422NothingMissingAndSavesNothing()
    {
        // Arrange
        var id = await SeedEndedAsync("DeliveryNote");
        await AttachAsync(id, TripDocument.DeliveryNote);
        await using var factory = CreateFactory();

        // Act
        var response = await AcceptAsync(BackOfficeClient(factory), id, "Motivo");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        body.GetProperty("errorCode").GetString().ShouldBe(IssueErrors.NothingMissing.Code);
        body.GetProperty("detail").GetString().ShouldBe("Il viaggio non ha più documenti mancanti.");
        (await TheTripAsync()).IssueAcceptedAt.ShouldBeNull();
    }

    [Fact]
    public async Task Accept_TwoAcceptancesAtTheSameMoment_SaveOneAndTheLoserIsAlreadyAccepted()
    {
        // Arrange
        var id = await SeedEndedAsync("WasteForm");
        var versionBefore = (await TheTripAsync()).Version;
        HttpClient? client = null;
        await using var factory = CreateFactory(() => AcceptAsync(client!, id, "Vincitore"));
        client = BackOfficeClient(factory);

        // Act
        var response = await AcceptAsync(client, id, "Perdente");

        // Assert
        await response.ShouldBeProblemAsync(HttpStatusCode.UnprocessableEntity, IssueErrors.AlreadyAccepted, Ct);
        var trip = await TheTripAsync();
        trip.IssueAcceptanceReason.ShouldBe("Vincitore");
        trip.Version.ShouldBe(versionBefore + 1);
    }

    [Fact]
    public async Task Accept_AnUnknownTrip_Returns404()
    {
        // Arrange
        await using var factory = CreateFactory();

        // Act
        var response = await AcceptAsync(BackOfficeClient(factory), Guid.NewGuid(), "Motivo");

        // Assert
        await response.ShouldBeProblemAsync(HttpStatusCode.NotFound, TripErrors.NotFound, Ct);
    }

    [Theory]
    [InlineData("Planned")]
    [InlineData("InProgress")]
    [InlineData("Deleted")]
    public async Task Accept_ATripThatIsNotEnded_Returns404AndSavesNothing(string kind)
    {
        // Arrange
        var trip = kind == "InProgress"
            ? TripSeeder.BuildInProgress(
                TripId.New(), _driverId, _customer.Id, _tractor.Id, null, null, null, Today,
                new TimeOnly(9, 0), NowUtc, FakeCurrentUser.ActorId)
            : TripSeeder.BuildPlanned(
                TripId.New(), _driverId, _customer.Id, _tractor.Id, null, null, null, NowUtc, FakeCurrentUser.ActorId);
        if (kind == "Deleted")
        {
            trip.Delete(NowUtc, FakeCurrentUser.ActorId).IsSuccess.ShouldBeTrue();
        }

        var id = await SaveAsync(trip);
        await using var factory = CreateFactory();

        // Act
        var response = await AcceptAsync(BackOfficeClient(factory), id, "Motivo");

        // Assert
        await response.ShouldBeProblemAsync(HttpStatusCode.NotFound, TripErrors.NotFound, Ct);
        (await TheTripAsync()).IssueAcceptedAt.ShouldBeNull();
    }

    [Fact]
    public async Task Accept_AsADriver_Returns403AndSavesNothing()
    {
        // Arrange
        var id = await SeedEndedAsync("WasteForm");
        await using var factory = CreateFactory();

        // Act
        var response = await AcceptAsync(TestCaller.DriverWith(_driverId).ApplyTo(factory.CreateClient()), id, "Motivo");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await TheTripAsync()).IssueAcceptedAt.ShouldBeNull();
    }

    [Fact]
    public async Task Accept_Anonymous_Returns401()
    {
        // Arrange
        var id = await SeedEndedAsync("WasteForm");
        await using var factory = CreateFactory();

        // Act
        var response = await AcceptAsync(factory.CreateClient(), id, "Motivo");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Detail_OfAnOpenIssue_ListsTheMissingDocumentsInTheOrderOfTheDocuments()
    {
        // Arrange
        var id = await SeedEndedAsync("WasteForm", "DailySummary", "DeliveryNote", "DeliverySlip");
        await AttachAsync(id, TripDocument.DeliverySlip);
        await AttachAsync(id, TripDocument.DeliveryNote, removed: true);
        await using var factory = CreateFactory();

        // Act
        var detail = await DetailAsync(BackOfficeClient(factory), id);

        // Assert
        MissingOf(detail).ShouldBe(["DeliveryNote", "WasteForm"]);
        detail.GetProperty("issueAcceptance").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Detail_OfATripWithEveryRequiredDocumentAttached_ListsNothingMissing()
    {
        // Arrange
        var id = await SeedEndedAsync("DeliveryNote", "WasteForm");
        await AttachAsync(id, TripDocument.DeliveryNote);
        await AttachAsync(id, TripDocument.WasteForm);
        await using var factory = CreateFactory();

        // Act
        var detail = await DetailAsync(BackOfficeClient(factory), id);

        // Assert
        MissingOf(detail).ShouldBeEmpty();
    }

    [Fact]
    public async Task Detail_OfAnAcceptedTripWhoseUserIsUnknown_GivesAnEmptyUserName()
    {
        // Arrange
        _users.Accounts.Clear();
        var id = await SeedEndedAsync("WasteForm");
        await using var factory = CreateFactory();
        var client = BackOfficeClient(factory);
        (await AcceptAsync(client, id, "Motivo")).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // Act
        var detail = await DetailAsync(client, id);

        // Assert
        detail.GetProperty("issueAcceptance").GetProperty("acceptedBy").GetString().ShouldBe(string.Empty);
    }

    [Fact]
    public async Task Detail_OfAnAcceptedTrip_KeepsTheAcceptanceWhenTheMissingDocumentIsAttachedLater()
    {
        // Arrange
        var id = await SeedEndedAsync("WasteForm");
        await using var factory = CreateFactory();
        var client = BackOfficeClient(factory);
        (await AcceptAsync(client, id, "Motivo")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await AttachAsync(id, TripDocument.WasteForm);

        // Act
        var detail = await DetailAsync(client, id);

        // Assert
        detail.GetProperty("issueAcceptance").GetProperty("reason").GetString().ShouldBe("Motivo");
        MissingOf(detail).ShouldBeEmpty();
        var waste = detail.GetProperty("documents").EnumerateArray()
            .Single(d => d.GetProperty("document").GetString() == "WasteForm");
        waste.GetProperty("attachments").GetArrayLength().ShouldBe(1);
    }

    [Fact]
    public async Task Detail_OfAnAcceptedTrip_IsNotAnIssueAgainWhenAnAttachmentIsRemovedLater()
    {
        // Arrange
        var id = await SeedEndedAsync("WasteForm");
        await using var factory = CreateFactory();
        var client = BackOfficeClient(factory);
        (await AcceptAsync(client, id, "Motivo")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await AttachAsync(id, TripDocument.WasteForm);
        await using (var db = NewContext())
        {
            var form = await db.TripAttachments.SingleAsync(Ct);
            form.Remove(NowUtc, FakeCurrentUser.ActorId);
            await db.SaveChangesAsync(Ct);
        }

        // Act
        var detail = await DetailAsync(client, id);

        // Assert
        MissingOf(detail).ShouldBeEmpty();
        detail.GetProperty("issueAcceptance").GetProperty("reason").GetString().ShouldBe("Motivo");
    }

    [Fact]
    public async Task BackOffice_HasNoRouteThatAddsOrRemovesAnAttachment()
    {
        // Arrange
        await using var factory = CreateFactory();

        // Act
        var writes = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => (e.RoutePattern.RawText ?? string.Empty).StartsWith("/api/operations/backoffice/", StringComparison.Ordinal)
                && (e.RoutePattern.RawText ?? string.Empty).Contains("attachment", StringComparison.OrdinalIgnoreCase))
            .SelectMany(e => e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? [])
            .Where(m => m != "GET")
            .ToList();

        // Assert
        writes.ShouldBeEmpty();
    }

    /// <summary>Runs <c>beforeSave</c> once, just before the first save of the host reaches the database.</summary>
    private sealed class CompetingSave(Func<Task>? beforeSave) : SaveChangesInterceptor
    {
        private bool _ran;

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (!_ran && beforeSave is not null)
            {
                _ran = true;
                await beforeSave();
            }

            return result;
        }
    }
}
