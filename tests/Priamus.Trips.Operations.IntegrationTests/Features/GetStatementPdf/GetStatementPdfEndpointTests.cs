using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Priamus.Trips.IntegrationTesting;
using Priamus.Trips.Operations.Domain.Trips;
using Priamus.Trips.Operations.IntegrationTests.Infrastructure;
using Priamus.Trips.Operations.IntegrationTests.TestData;
using Priamus.Trips.Registry.Contracts;
using Priamus.Trips.SharedKernel.Time;
using Shouldly;
using Xunit;
using RegistryContracts = Priamus.Trips.Registry.Contracts;

namespace Priamus.Trips.Operations.IntegrationTests.Features.GetStatementPdf;

/// <summary>
/// Endpoint integration tests for <c>GET /api/operations/backoffice/statements/{customerId}/pdf</c>, with the
/// registry replaced by <see cref="FakeTripRegistry"/>, a clock fixed at 12:00 in Italy on 2026-06-15 and the
/// test authentication scheme. What the pages say is checked on the document model by unit tests.
/// </summary>
public sealed class GetStatementPdfEndpointTests : OperationsIntegrationTestBase
{
    private const string June = "?from=2026-06-01&to=2026-06-30";
    private static readonly DateTime NowUtc = new(2026, 6, 15, 10, 0, 0, DateTimeKind.Utc);

    private readonly FakeTripRegistry _registry = new();
    private readonly Guid _mario = Guid.NewGuid();
    private readonly TripCustomer _alfa = new(Guid.NewGuid(), "Alfa \"SRL\"/Sud", "00000000001");
    private readonly TripCustomer _beta = new(Guid.NewGuid(), "Beta SPA", null);
    private readonly TripVehicle _tractor = new(Guid.NewGuid(), "AA111AA", "Iveco Stralis", TripVehicleKind.Tractor, false);

    private long _number;

    public GetStatementPdfEndpointTests(PostgresFixture fixture) : base(fixture)
    {
        _registry.Drivers[_mario] = new TripDriver("Mario", "Rossi");
        _registry.Customers.AddRange([_alfa, _beta]);
        _registry.Vehicles.Add(_tractor);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<HttpResponseMessage> GetAsync(string role, Guid customerId, string query)
    {
        await using var factory = ApiFactory.Create(
            ConnectionString,
            services =>
            {
                services.RemoveAll<IClock>();
                services.AddSingleton<IClock>(new FixedClockStub(NowUtc));
                services.AddSingleton<ITripRegistry>(_registry);
            },
            useTestAuthentication: true);
        var client = TestCaller.WithRole(role).ApplyTo(factory.CreateClient());
        return await client.GetAsync($"/api/operations/backoffice/statements/{customerId}/pdf{query}", Ct);
    }

    private async Task SeedEndedAsync(TripCustomer customer, DateOnly day)
    {
        var priced = TripSeeder.Priced(RegistryContracts.TripMeasureKind.StartAndEnd, 80m, 40m, 120);
        var trip = TripSeeder.Build(
            TripId.New(), _mario, customer.Id, _tractor.Id, null, null, null, day, new TimeOnly(8, 0), new TimeOnly(10, 0),
            null, null, priced, ++_number, NowUtc, FakeCurrentUser.ActorId);

        await new TripSeeder(ConnectionString).SaveAsync(trip);
    }

    [Theory]
    [InlineData("?from=2026-06-01&to=2026-06-30", "Rendiconto Alfa SRLSud giugno 2026.pdf")]
    [InlineData("?from=2026-06-01&to=2026-06-15", "Rendiconto Alfa SRLSud dal 01-06-2026 al 15-06-2026.pdf")]
    public async Task Get_IsAPdfFileNamedAfterTheCustomerAndThePeriod(string query, string fileName)
    {
        // Arrange
        await SeedEndedAsync(_alfa, new DateOnly(2026, 6, 10));

        // Act
        using var response = await GetAsync("BackOffice", _alfa.Id, query);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/pdf");
        response.Content.Headers.ContentDisposition!.DispositionType.ShouldBe("attachment");
        response.Content.Headers.ContentDisposition.FileNameStar.ShouldBe(fileName);
        response.Content.Headers.ContentDisposition.FileName.ShouldNotBeNullOrEmpty();
        var bytes = await response.Content.ReadAsByteArrayAsync(Ct);
        Encoding.ASCII.GetString(bytes, 0, 5).ShouldBe("%PDF-");
    }

    [Fact]
    public async Task Get_ACustomerWithNoEndedTripInThePeriod_Returns404WithTheItalianText()
    {
        // Arrange: Alfa has trips only outside the period and one still in progress; Beta has one in the period.
        await SeedEndedAsync(_alfa, new DateOnly(2026, 5, 31));
        await SeedEndedAsync(_alfa, new DateOnly(2026, 7, 1));
        await new TripSeeder(ConnectionString).SaveAsync(TripSeeder.BuildInProgress(
            TripId.New(), _mario, _alfa.Id, _tractor.Id, null, null, null, new DateOnly(2026, 6, 15),
            new TimeOnly(8, 0), NowUtc, FakeCurrentUser.ActorId));
        await SeedEndedAsync(_beta, new DateOnly(2026, 6, 10));

        // Act
        using var response = await GetAsync("BackOffice", _alfa.Id, June);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        body.GetProperty("errorCode").GetString().ShouldBe("Operations.Statement.NotFound");
        body.GetProperty("detail").GetString().ShouldBe("Il cliente non ha viaggi conclusi nel periodo.");
    }

    [Fact]
    public async Task Get_AnUnknownCustomer_Returns404()
    {
        // Arrange
        await SeedEndedAsync(_alfa, new DateOnly(2026, 6, 10));

        // Act
        using var response = await GetAsync("BackOffice", Guid.NewGuid(), June);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        body.GetProperty("errorCode").GetString().ShouldBe("Operations.Statement.NotFound");
    }

    [Theory]
    [InlineData("")]
    [InlineData("?from=2026-06-01")]
    [InlineData("?to=2026-06-30")]
    [InlineData("?from=2026-06-30&to=2026-06-01")]
    public async Task Get_AMissingBoundOrAFromAfterTheTo_Returns400WithErrors(string query)
    {
        // Arrange
        await SeedEndedAsync(_alfa, new DateOnly(2026, 6, 10));

        // Act
        using var response = await GetAsync("BackOffice", _alfa.Id, query);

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
        await SeedEndedAsync(_alfa, new DateOnly(2026, 6, 10));

        // Act
        using var response = await GetAsync(role, _alfa.Id, June);

        // Assert
        response.StatusCode.ShouldBe(expected);
    }
}
