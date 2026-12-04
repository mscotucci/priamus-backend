using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Priamus.Trips.IntegrationTesting;
using Priamus.Trips.Operations.Domain.Attachments;
using Priamus.Trips.Operations.Domain.Trips;
using Priamus.Trips.Operations.Features.Statements;
using Priamus.Trips.Operations.IntegrationTests.Infrastructure;
using Priamus.Trips.Operations.IntegrationTests.TestData;
using Priamus.Trips.Operations.Persistence;
using Priamus.Trips.Registry.Contracts;
using Priamus.Trips.SharedKernel.Time;
using Shouldly;
using Xunit;
using RegistryContracts = Priamus.Trips.Registry.Contracts;

namespace Priamus.Trips.Operations.IntegrationTests.Features.ListStatements;

/// <summary>
/// Endpoint integration tests for <c>GET /api/operations/backoffice/statements</c>, with the registry replaced
/// by <see cref="FakeTripRegistry"/>, a clock fixed at 12:00 in Italy on 2026-06-15 and the test
/// authentication scheme.
/// </summary>
public sealed class ListStatementsEndpointTests : OperationsIntegrationTestBase
{
    private const string Url = "/api/operations/backoffice/statements";
    private const string June = "?from=2026-06-01&to=2026-06-30";

    private static readonly DateTime NowUtc = new(2026, 6, 15, 10, 0, 0, DateTimeKind.Utc);
    private static readonly string[] Ddt = ["DeliveryNote"];

    private readonly FakeTripRegistry _registry = new();
    private readonly Guid _mario = Guid.NewGuid();
    private readonly TripCustomer _alfa = new(Guid.NewGuid(), "Alfa SRL", "00000000001");
    private readonly TripCustomer _beta = new(Guid.NewGuid(), "Beta SPA", null);
    private readonly TripCustomer _gamma = new(Guid.NewGuid(), "alfa Due SRL", "00000000003");
    private readonly TripVehicle _tractor = new(Guid.NewGuid(), "AA111AA", "Iveco Stralis", TripVehicleKind.Tractor, true);

    private long _number;

    public ListStatementsEndpointTests(PostgresFixture fixture) : base(fixture)
    {
        _registry.Drivers[_mario] = new TripDriver("Mario", "Rossi");
        _registry.Customers.AddRange([_alfa, _beta, _gamma]);
        _registry.Vehicles.Add(_tractor);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private WebApplicationFactory<Program> CreateFactory() =>
        ApiFactory.Create(
            ConnectionString,
            services =>
            {
                services.RemoveAll<IClock>();
                services.AddSingleton<IClock>(new FixedClockStub(NowUtc));
                services.AddSingleton<ITripRegistry>(_registry);
            },
            useTestAuthentication: true);

    private async Task<JsonElement> GetAsync(string query = June)
    {
        await using var factory = CreateFactory();
        var client = TestCaller.WithRole("BackOffice").ApplyTo(factory.CreateClient());
        var response = await client.GetAsync(Url + query, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    private async Task<Guid> SeedEndedAsync(
        TripCustomer customer,
        DateOnly day,
        RegistryContracts.TripMeasureKind measure = RegistryContracts.TripMeasureKind.StartAndEnd,
        decimal total = 60m,
        bool isNight = false,
        bool nightSurcharge = true,
        string[]? required = null,
        bool accepted = false)
    {
        var trip = TripSeeder.Build(
            TripId.New(),
            _mario,
            customer.Id,
            _tractor.Id,
            null,
            null,
            null,
            day,
            new TimeOnly(8, 0),
            new TimeOnly(10, 0),
            measure == RegistryContracts.TripMeasureKind.Weight ? 1000 : null,
            measure == RegistryContracts.TripMeasureKind.Distance ? 50 : null,
            TripSeeder.Priced(measure, total, isNight: isNight, nightSurcharge: nightSurcharge) with
            {
                RequiredDocuments = required ?? [],
            },
            ++_number,
            NowUtc,
            FakeCurrentUser.ActorId);
        if (accepted)
        {
            trip.AcceptIssue("Mai arrivato.", NowUtc, FakeCurrentUser.ActorId, new HashSet<TripDocument>())
                .IsSuccess.ShouldBeTrue();
        }

        await new TripSeeder(ConnectionString).SaveAsync(trip);
        return trip.Id.Value;
    }

    private static JsonElement RowOf(JsonElement body, TripCustomer customer) =>
        body.GetProperty("rows").EnumerateArray()
            .Single(r => r.GetProperty("customer").GetProperty("id").GetGuid() == customer.Id);

    private static decimal? Amount(JsonElement row, string property) =>
        row.GetProperty(property).ValueKind == JsonValueKind.Null ? null : row.GetProperty(property).GetDecimal();

    [Fact]
    public async Task Get_SumsTheEndedTripsPerCustomerAndPerPricingMode_NullWhenTheCustomerHasNoTripOfAMode()
    {
        // Arrange
        var day = new DateOnly(2026, 6, 10);
        await SeedEndedAsync(_alfa, day, RegistryContracts.TripMeasureKind.StartAndEnd, 100m);
        await SeedEndedAsync(_alfa, day, RegistryContracts.TripMeasureKind.StartAndEnd, 50.50m);
        await SeedEndedAsync(_alfa, day, RegistryContracts.TripMeasureKind.Weight, 200m);
        await SeedEndedAsync(_alfa, day, RegistryContracts.TripMeasureKind.Distance, 30m);
        await SeedEndedAsync(_alfa, day, RegistryContracts.TripMeasureKind.StartOnly, 95m);
        await SeedEndedAsync(_beta, day, RegistryContracts.TripMeasureKind.Weight, 40m);

        // Act
        var body = await GetAsync();

        // Assert
        var alfa = RowOf(body, _alfa);
        alfa.GetProperty("customer").GetProperty("companyName").GetString().ShouldBe("Alfa SRL");
        alfa.GetProperty("customer").GetProperty("vatNumber").GetString().ShouldBe("00000000001");
        alfa.GetProperty("trips").GetInt32().ShouldBe(5);
        Amount(alfa, "byHour").ShouldBe(150.50m);
        Amount(alfa, "byWeight").ShouldBe(200m);
        Amount(alfa, "byDistance").ShouldBe(30m);
        Amount(alfa, "byTrip").ShouldBe(95m);
        Amount(alfa, "amount").ShouldBe(475.50m);

        var beta = RowOf(body, _beta);
        beta.GetProperty("trips").GetInt32().ShouldBe(1);
        Amount(beta, "byHour").ShouldBeNull();
        Amount(beta, "byWeight").ShouldBe(40m);
        Amount(beta, "byDistance").ShouldBeNull();
        Amount(beta, "byTrip").ShouldBeNull();
        Amount(beta, "amount").ShouldBe(40m);
    }

    [Fact]
    public async Task Get_NightTrips_AreThoseAtTheNightPriceWithTheSurchargeAndTheirAmountKeepsTheCallFee()
    {
        // Arrange: the 65 total is a night trip with its call fee included; a night-band trip of a contract
        // with no surcharge is not a night trip.
        var day = new DateOnly(2026, 6, 10);
        await SeedEndedAsync(_alfa, day, total: 65m, isNight: true, nightSurcharge: true);
        await SeedEndedAsync(_alfa, day, total: 80m, isNight: true, nightSurcharge: true);
        await SeedEndedAsync(_alfa, day, total: 60m, isNight: true, nightSurcharge: false);
        await SeedEndedAsync(_alfa, day, total: 10m, isNight: false, nightSurcharge: true);

        // Act
        var body = await GetAsync();

        // Assert
        var alfa = RowOf(body, _alfa);
        alfa.GetProperty("trips").GetInt32().ShouldBe(4);
        alfa.GetProperty("nightTrips").GetInt32().ShouldBe(2);
        Amount(alfa, "nightAmount").ShouldBe(145m);
        Amount(alfa, "amount").ShouldBe(215m);
        body.GetProperty("totals").GetProperty("nightTrips").GetInt32().ShouldBe(2);
        Amount(body.GetProperty("totals"), "nightAmount").ShouldBe(145m);
    }

    [Fact]
    public async Task Get_NightFigures_AgreeWithTheNightFlagOfTheStatementLines()
    {
        // Arrange: a day trip, a night trip with its call fee and a night-band trip with no surcharge.
        var day = new DateOnly(2026, 6, 10);
        await SeedEndedAsync(_alfa, day, total: 60m, isNight: false, nightSurcharge: true);
        await SeedEndedAsync(_alfa, day, total: 75m, isNight: true, nightSurcharge: true);
        await SeedEndedAsync(_alfa, day, total: 62m, isNight: true, nightSurcharge: false);

        // Act
        var body = await GetAsync();
        await using var db = new OperationsDbContext(
            new DbContextOptionsBuilder<OperationsDbContext>().UseNpgsql(ConnectionString).Options);
        var lines = await new StatementLinesHandler(db, _registry)
            .HandleAsync(new DateOnly(2026, 6, 1), new DateOnly(2026, 6, 30), _alfa.Id, Ct);

        // Assert
        var night = lines.Where(l => l.IsNight).ToList();
        night.Count.ShouldBe(1);
        var alfa = RowOf(body, _alfa);
        alfa.GetProperty("nightTrips").GetInt32().ShouldBe(night.Count);
        Amount(alfa, "nightAmount").ShouldBe(night.Sum(l => l.Total));
    }

    [Fact]
    public async Task Get_CountsOnlyEndedTripsWhoseDayIsInThePeriod_BothBoundsIncluded()
    {
        // Arrange
        await SeedEndedAsync(_alfa, new DateOnly(2026, 5, 31), total: 1000m);
        await SeedEndedAsync(_alfa, new DateOnly(2026, 6, 1), total: 1m);
        await SeedEndedAsync(_alfa, new DateOnly(2026, 6, 30), total: 2m);
        await SeedEndedAsync(_alfa, new DateOnly(2026, 7, 1), total: 1000m);

        var planned = TripSeeder.BuildPlanned(
            TripId.New(), _mario, _alfa.Id, _tractor.Id, null, null, null, NowUtc, FakeCurrentUser.ActorId);
        await new TripSeeder(ConnectionString).SaveAsync(planned);
        var deletedPlanned = TripSeeder.BuildPlanned(
            TripId.New(), _mario, _alfa.Id, _tractor.Id, null, null, null, NowUtc, FakeCurrentUser.ActorId);
        deletedPlanned.Delete(NowUtc, FakeCurrentUser.ActorId).IsSuccess.ShouldBeTrue();
        await new TripSeeder(ConnectionString).SaveAsync(deletedPlanned);
        var inProgress = TripSeeder.BuildInProgress(
            TripId.New(), _mario, _alfa.Id, _tractor.Id, null, null, null, new DateOnly(2026, 6, 15),
            new TimeOnly(8, 0), NowUtc, FakeCurrentUser.ActorId);
        await new TripSeeder(ConnectionString).SaveAsync(inProgress);
        var deletedInProgress = TripSeeder.BuildInProgress(
            TripId.New(), Guid.NewGuid(), _alfa.Id, _tractor.Id, null, null, null, new DateOnly(2026, 6, 15),
            new TimeOnly(8, 0), NowUtc, FakeCurrentUser.ActorId);
        deletedInProgress.Delete(NowUtc, FakeCurrentUser.ActorId).IsSuccess.ShouldBeTrue();
        await new TripSeeder(ConnectionString).SaveAsync(deletedInProgress);

        // Act
        var body = await GetAsync();

        // Assert
        var alfa = RowOf(body, _alfa);
        alfa.GetProperty("trips").GetInt32().ShouldBe(2);
        Amount(alfa, "amount").ShouldBe(3m);
    }

    [Fact]
    public async Task Get_OrdersTheRowsByAmountDescendingThenCompanyNameThenCustomerId()
    {
        // Arrange: Alfa SRL and alfa Due SRL tie on the amount; the name decides, ignoring case.
        var day = new DateOnly(2026, 6, 10);
        await SeedEndedAsync(_beta, day, total: 500m);
        await SeedEndedAsync(_gamma, day, total: 100m);
        await SeedEndedAsync(_alfa, day, total: 100m);

        // Act
        var body = await GetAsync();

        // Assert
        body.GetProperty("rows").EnumerateArray()
            .Select(r => r.GetProperty("customer").GetProperty("companyName").GetString())
            .ShouldBe(["Beta SPA", "alfa Due SRL", "Alfa SRL"]);
    }

    [Fact]
    public async Task Get_FiguresAndTotalsCoverEveryRow()
    {
        // Arrange
        var day = new DateOnly(2026, 6, 10);
        await SeedEndedAsync(_alfa, day, RegistryContracts.TripMeasureKind.StartAndEnd, 100m);
        await SeedEndedAsync(_alfa, day, RegistryContracts.TripMeasureKind.Weight, 20m, isNight: true);
        await SeedEndedAsync(_beta, day, RegistryContracts.TripMeasureKind.StartAndEnd, 30m);

        // Act
        var body = await GetAsync();

        // Assert
        var figures = body.GetProperty("figures");
        figures.GetProperty("trips").GetInt32().ShouldBe(3);
        figures.GetProperty("customers").GetInt32().ShouldBe(2);
        figures.GetProperty("amount").GetDecimal().ShouldBe(150m);

        var totals = body.GetProperty("totals");
        totals.GetProperty("customer").ValueKind.ShouldBe(JsonValueKind.Null);
        totals.GetProperty("trips").GetInt32().ShouldBe(3);
        Amount(totals, "byHour").ShouldBe(130m);
        Amount(totals, "byWeight").ShouldBe(20m);
        Amount(totals, "byDistance").ShouldBeNull();
        Amount(totals, "byTrip").ShouldBeNull();
        totals.GetProperty("nightTrips").GetInt32().ShouldBe(1);
        Amount(totals, "nightAmount").ShouldBe(20m);
        Amount(totals, "amount").ShouldBe(150m);
    }

    [Fact]
    public async Task Get_IssueTripsAreCountedInTheAmounts_AndTheOpenIssuesAreCountedPerCustomerAndInAll()
    {
        // Arrange: Alfa has two open issues; Beta has one trip with its document attached and one accepted issue.
        var day = new DateOnly(2026, 6, 10);
        await SeedEndedAsync(_alfa, day, total: 10m, required: Ddt);
        await SeedEndedAsync(_alfa, day, total: 20m, required: Ddt);
        await SeedEndedAsync(_alfa, day, total: 30m);
        var attached = await SeedEndedAsync(_beta, day, total: 40m, required: Ddt);
        await using (var db = new OperationsDbContext(
            new DbContextOptionsBuilder<OperationsDbContext>().UseNpgsql(ConnectionString).Options))
        {
            db.TripAttachments.Add(TripAttachment.Add(
                new TripAttachmentId(Guid.NewGuid()), new TripId(attached), TripDocument.DeliveryNote,
                AttachmentFileKind.Jpeg, 64, NowUtc, FakeCurrentUser.ActorId));
            await db.SaveChangesAsync(Ct);
        }

        await SeedEndedAsync(_beta, day, total: 50m, required: Ddt, accepted: true);

        // Act
        var body = await GetAsync();

        // Assert
        var alfa = RowOf(body, _alfa);
        Amount(alfa, "amount").ShouldBe(60m);
        alfa.GetProperty("openIssues").GetInt32().ShouldBe(2);
        var beta = RowOf(body, _beta);
        Amount(beta, "amount").ShouldBe(90m);
        beta.GetProperty("openIssues").GetInt32().ShouldBe(0);
        body.GetProperty("openIssues").GetInt32().ShouldBe(2);
        body.GetProperty("totals").GetProperty("openIssues").GetInt32().ShouldBe(2);
    }

    [Fact]
    public async Task Get_OpenIssuesOutsideThePeriod_AreNotCounted()
    {
        // Arrange
        await SeedEndedAsync(_alfa, new DateOnly(2026, 6, 10), total: 10m);
        await SeedEndedAsync(_alfa, new DateOnly(2026, 7, 10), total: 20m, required: Ddt);

        // Act
        var body = await GetAsync();

        // Assert
        body.GetProperty("openIssues").GetInt32().ShouldBe(0);
        RowOf(body, _alfa).GetProperty("openIssues").GetInt32().ShouldBe(0);
    }

    [Fact]
    public async Task Get_ACustomerKnownToTheRegistryButNotOffered_IsStillListedWithItsNameAndVatNumber()
    {
        // Arrange: the registry describes a customer whatever its status; here one that no list offers.
        var closed = new TripCustomer(Guid.NewGuid(), "Chiusa SRL", "00000000009");
        _registry.Customers.Add(closed);
        await SeedEndedAsync(closed, new DateOnly(2026, 6, 10), total: 70m);

        // Act
        var body = await GetAsync();

        // Assert
        var row = RowOf(body, closed);
        row.GetProperty("customer").GetProperty("companyName").GetString().ShouldBe("Chiusa SRL");
        row.GetProperty("customer").GetProperty("vatNumber").GetString().ShouldBe("00000000009");
    }

    [Fact]
    public async Task Get_AnEmptyPeriod_HasNoRowsNoFiguresNoTotalsAndNoOpenIssues()
    {
        // Arrange: a trip outside the period, with an open issue.
        await SeedEndedAsync(_alfa, new DateOnly(2026, 7, 10), required: Ddt);

        // Act
        var body = await GetAsync();

        // Assert
        body.GetProperty("rows").GetArrayLength().ShouldBe(0);
        body.GetProperty("figures").ValueKind.ShouldBe(JsonValueKind.Null);
        body.GetProperty("totals").ValueKind.ShouldBe(JsonValueKind.Null);
        body.GetProperty("openIssues").GetInt32().ShouldBe(0);
    }

    [Theory]
    [InlineData("")]
    [InlineData("?from=2026-06-01")]
    [InlineData("?to=2026-06-30")]
    [InlineData("?from=2026-06-30&to=2026-06-01")]
    public async Task Get_AMissingBoundOrAFromAfterTheTo_Returns400WithErrors(string query)
    {
        // Arrange
        await using var factory = CreateFactory();
        var client = TestCaller.WithRole("BackOffice").ApplyTo(factory.CreateClient());

        // Act
        var response = await client.GetAsync(Url + query, Ct);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        body.GetProperty("errors").EnumerateObject().ShouldNotBeEmpty();
    }

    [Theory]
    [InlineData("BackOffice", HttpStatusCode.OK)]
    [InlineData("Admin", HttpStatusCode.OK)]
    [InlineData("Driver", HttpStatusCode.Forbidden)]
    public async Task Get_IsForBackOfficeAndAdminOnly(string role, HttpStatusCode expected)
    {
        // Arrange
        await using var factory = CreateFactory();
        var client = TestCaller.WithRole(role).ApplyTo(factory.CreateClient());

        // Act
        var response = await client.GetAsync(Url + June, Ct);

        // Assert
        response.StatusCode.ShouldBe(expected);
    }
}
