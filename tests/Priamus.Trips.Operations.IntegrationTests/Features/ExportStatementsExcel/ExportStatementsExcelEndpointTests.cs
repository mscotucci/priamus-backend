using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Priamus.Trips.IntegrationTesting;
using Priamus.Trips.Operations.Domain.Attachments;
using Priamus.Trips.Operations.Domain.Trips;
using Priamus.Trips.Operations.IntegrationTests.Infrastructure;
using Priamus.Trips.Operations.IntegrationTests.TestData;
using Priamus.Trips.Registry.Contracts;
using Priamus.Trips.SharedKernel.Time;
using Shouldly;
using Xunit;
using RegistryContracts = Priamus.Trips.Registry.Contracts;

namespace Priamus.Trips.Operations.IntegrationTests.Features.ExportStatementsExcel;

/// <summary>
/// Endpoint integration tests for <c>GET /api/operations/backoffice/statements/excel</c>, with the registry
/// replaced by <see cref="FakeTripRegistry"/>, a clock fixed at 12:00 in Italy on 2026-06-15 and the test
/// authentication scheme. The returned bytes are opened with ClosedXML and the cells asserted.
/// </summary>
public sealed class ExportStatementsExcelEndpointTests : OperationsIntegrationTestBase
{
    private const string Url = "/api/operations/backoffice/statements/excel";
    private const string StatementsUrl = "/api/operations/backoffice/statements";
    private const string June = "?from=2026-06-01&to=2026-06-30";
    private const string XlsxContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    private static readonly DateTime NowUtc = new(2026, 6, 15, 10, 0, 0, DateTimeKind.Utc);
    private static readonly string[] Ddt = ["DeliveryNote"];

    private readonly FakeTripRegistry _registry = new();
    private readonly Guid _mario = Guid.NewGuid();
    private readonly TripCustomer _alfa = new(Guid.NewGuid(), "Alfa SRL", "00000000001");
    private readonly TripCustomer _beta = new(Guid.NewGuid(), "Beta SPA", null);
    private readonly TripVehicle _tractor = new(Guid.NewGuid(), "AA111AA", "Iveco Stralis", TripVehicleKind.Tractor, true);
    private readonly TripVehicle _trailer = new(Guid.NewGuid(), "TT222TT", "Cisterna", TripVehicleKind.Trailer, false);
    private readonly TripLocation _depot = new(Guid.NewGuid(), "Deposito", "Bari");
    private readonly TripLocation _site = new(Guid.NewGuid(), "Cantiere", "Lecce");

    private long _number;

    public ExportStatementsExcelEndpointTests(PostgresFixture fixture) : base(fixture)
    {
        _registry.Drivers[_mario] = new TripDriver("Mario", "Rossi");
        _registry.Customers.AddRange([_alfa, _beta]);
        _registry.Vehicles.AddRange([_tractor, _trailer]);
        _registry.Locations.AddRange([_depot, _site]);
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

    private async Task<HttpResponseMessage> GetAsync(string role, string query)
    {
        await using var factory = CreateFactory();
        var client = TestCaller.WithRole(role).ApplyTo(factory.CreateClient());
        return await client.GetAsync(Url + query, Ct);
    }

    private async Task<XLWorkbook> WorkbookAsync(string query = June)
    {
        using var response = await GetAsync("BackOffice", query);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return new XLWorkbook(new MemoryStream(await response.Content.ReadAsByteArrayAsync(Ct)));
    }

    private async Task SeedEndedAsync(
        TripCustomer customer,
        DateOnly day,
        RegistryContracts.TripMeasureKind measure,
        decimal total,
        int? quantity,
        decimal unitPrice,
        bool withPlaces = true,
        TripVehicle? trailer = null,
        bool isNight = false,
        decimal? nightCallFee = null,
        bool minimumApplied = false,
        string[]? required = null,
        bool accepted = false)
    {
        var priced = TripSeeder.Priced(measure, total, unitPrice, quantity, isNight);
        priced = priced with
        {
            Pricing = priced.Pricing with { AppliedNightCallFee = nightCallFee, MinimumApplied = minimumApplied },
            RequiredDocuments = required ?? [],
        };
        var trip = TripSeeder.Build(
            TripId.New(),
            _mario,
            customer.Id,
            _tractor.Id,
            trailer?.Id,
            withPlaces ? _depot.Id : null,
            withPlaces ? _site.Id : null,
            day,
            new TimeOnly(8, 0),
            new TimeOnly(10, 0),
            measure == RegistryContracts.TripMeasureKind.Weight ? quantity : null,
            measure == RegistryContracts.TripMeasureKind.Distance ? quantity : null,
            priced,
            ++_number,
            NowUtc,
            FakeCurrentUser.ActorId);
        if (accepted)
        {
            trip.AcceptIssue("Mai arrivato.", NowUtc, FakeCurrentUser.ActorId, new HashSet<TripDocument>())
                .IsSuccess.ShouldBeTrue();
        }

        await new TripSeeder(ConnectionString).SaveAsync(trip);
    }

    private async Task SeedMixedAsync()
    {
        // Numbers follow the order of seeding; the trip day then number decides the order of the rows.
        await SeedEndedAsync(_alfa, new DateOnly(2026, 6, 11), RegistryContracts.TripMeasureKind.StartAndEnd, 220m, 330, 40m, trailer: _trailer);
        await SeedEndedAsync(_alfa, new DateOnly(2026, 6, 10), RegistryContracts.TripMeasureKind.Distance, 150m, 120, 1.2m, isNight: true, nightCallFee: 5m, required: Ddt);
        await SeedEndedAsync(_beta, new DateOnly(2026, 6, 10), RegistryContracts.TripMeasureKind.Weight, 422.40m, 3520, 120m, withPlaces: false);
        await SeedEndedAsync(_beta, new DateOnly(2026, 6, 12), RegistryContracts.TripMeasureKind.StartOnly, 95m, null, 95m, required: Ddt, accepted: true);
        await SeedEndedAsync(_alfa, new DateOnly(2026, 6, 12), RegistryContracts.TripMeasureKind.StartAndEnd, 80m, 45, 30m, minimumApplied: true);
    }

    private static string Text(IXLWorksheet sheet, int row, int column) => sheet.Cell(row, column).GetString();

    [Fact]
    public async Task Get_ViaggiHasOneRowPerEndedTripOfEveryCustomer_ByDayThenNumber_WithEveryColumn()
    {
        // Arrange
        await SeedMixedAsync();

        // Act
        using var workbook = await WorkbookAsync();

        // Assert
        workbook.Worksheets.Select(w => w.Name).ShouldBe(["Viaggi", "Per cliente"]);
        var sheet = workbook.Worksheet("Viaggi");
        Enumerable.Range(1, 18).Select(c => Text(sheet, 1, c)).ShouldBe(
        [
            "N.", "Data", "Cliente", "P.IVA", "Luoghi", "Autista", "Motrice", "Rimorchio", "Modalità", "Ore", "Kg", "Km",
            "Tariffa", "Notte", "Chiamata notturna", "Minimo applicato", "Importo", "Documenti mancanti",
        ]);
        sheet.LastRowUsed()!.RowNumber().ShouldBe(6);

        // Row 2: day 10, number 2: Alfa, by distance, night with its call fee, an open issue.
        sheet.Cell(2, 1).GetValue<long>().ShouldBe(2);
        sheet.Cell(2, 2).GetValue<DateTime>().ShouldBe(new DateTime(2026, 6, 10));
        Text(sheet, 2, 3).ShouldBe("Alfa SRL");
        Text(sheet, 2, 4).ShouldBe("00000000001");
        Text(sheet, 2, 5).ShouldBe("Deposito → Cantiere");
        Text(sheet, 2, 6).ShouldBe("M. Rossi");
        Text(sheet, 2, 7).ShouldBe("AA111AA");
        sheet.Cell(2, 8).IsEmpty().ShouldBeTrue();
        Text(sheet, 2, 9).ShouldBe("A km");
        sheet.Cell(2, 10).IsEmpty().ShouldBeTrue();
        sheet.Cell(2, 11).IsEmpty().ShouldBeTrue();
        sheet.Cell(2, 12).GetValue<decimal>().ShouldBe(120m);
        sheet.Cell(2, 13).GetValue<decimal>().ShouldBe(1.2m);
        Text(sheet, 2, 14).ShouldBe("sì");
        sheet.Cell(2, 15).GetValue<decimal>().ShouldBe(5m);
        Text(sheet, 2, 16).ShouldBe("no");
        sheet.Cell(2, 17).GetValue<decimal>().ShouldBe(150m);
        Text(sheet, 2, 18).ShouldBe("sì");

        // Row 3: day 10, number 3: Beta (no VAT number), by weight, no places.
        sheet.Cell(3, 1).GetValue<long>().ShouldBe(3);
        Text(sheet, 3, 3).ShouldBe("Beta SPA");
        sheet.Cell(3, 4).IsEmpty().ShouldBeTrue();
        Text(sheet, 3, 5).ShouldBe("—");
        Text(sheet, 3, 9).ShouldBe("A peso");
        sheet.Cell(3, 10).IsEmpty().ShouldBeTrue();
        sheet.Cell(3, 11).GetValue<decimal>().ShouldBe(3520m);
        sheet.Cell(3, 12).IsEmpty().ShouldBeTrue();
        sheet.Cell(3, 13).GetValue<decimal>().ShouldBe(120m);
        Text(sheet, 3, 14).ShouldBe("no");
        sheet.Cell(3, 15).IsEmpty().ShouldBeTrue();
        sheet.Cell(3, 17).GetValue<decimal>().ShouldBe(422.40m);
        Text(sheet, 3, 18).ShouldBe("no");

        // Row 4: day 11: Alfa, by hour 5.5, with a trailer.
        sheet.Cell(4, 1).GetValue<long>().ShouldBe(1);
        Text(sheet, 4, 8).ShouldBe("TT222TT");
        Text(sheet, 4, 9).ShouldBe("A ore");
        sheet.Cell(4, 10).GetValue<decimal>().ShouldBe(5.5m);
        sheet.Cell(4, 11).IsEmpty().ShouldBeTrue();
        sheet.Cell(4, 12).IsEmpty().ShouldBeTrue();
        sheet.Cell(4, 13).GetValue<decimal>().ShouldBe(40m);

        // Row 5: day 12, number 4: Beta, by trip, an accepted issue is not a missing document.
        sheet.Cell(5, 1).GetValue<long>().ShouldBe(4);
        Text(sheet, 5, 9).ShouldBe("A viaggio");
        sheet.Cell(5, 10).IsEmpty().ShouldBeTrue();
        sheet.Cell(5, 11).IsEmpty().ShouldBeTrue();
        sheet.Cell(5, 12).IsEmpty().ShouldBeTrue();
        sheet.Cell(5, 13).GetValue<decimal>().ShouldBe(95m);
        Text(sheet, 5, 18).ShouldBe("no");

        // Row 6: day 12, number 5: Alfa, by hour 0.75, the minimum applied.
        sheet.Cell(6, 1).GetValue<long>().ShouldBe(5);
        sheet.Cell(6, 10).GetValue<decimal>().ShouldBe(0.75m);
        Text(sheet, 6, 16).ShouldBe("sì");
        sheet.Cell(6, 17).GetValue<decimal>().ShouldBe(80m);
    }

    [Fact]
    public async Task Get_Cells_AreNumbersAndDatesNotText()
    {
        // Arrange
        await SeedMixedAsync();

        // Act
        using var workbook = await WorkbookAsync();

        // Assert
        var sheet = workbook.Worksheet("Viaggi");
        sheet.Cell(2, 1).DataType.ShouldBe(XLDataType.Number);
        sheet.Cell(2, 2).DataType.ShouldBe(XLDataType.DateTime);
        sheet.Cell(2, 12).DataType.ShouldBe(XLDataType.Number);
        sheet.Cell(2, 13).DataType.ShouldBe(XLDataType.Number);
        sheet.Cell(2, 15).DataType.ShouldBe(XLDataType.Number);
        sheet.Cell(2, 17).DataType.ShouldBe(XLDataType.Number);
        sheet.Cell(2, 17).Style.NumberFormat.Format.ShouldBe("#,##0.00 \"€\"");
        sheet.Cell(3, 11).DataType.ShouldBe(XLDataType.Number);
        sheet.Cell(4, 10).DataType.ShouldBe(XLDataType.Number);

        var customers = workbook.Worksheet("Per cliente");
        for (var column = 3; column <= 11; column++)
        {
            customers.Cell(2, column).DataType.ShouldBeOneOf(XLDataType.Number, XLDataType.Blank);
        }

        customers.Cell(2, 10).DataType.ShouldBe(XLDataType.Number);
    }

    [Fact]
    public async Task Get_HoldsOnlyEndedTripsOfThePeriod()
    {
        // Arrange: ended trips inside the period, one before and one after, a planned and an in progress trip.
        var hour = RegistryContracts.TripMeasureKind.StartAndEnd;
        await SeedEndedAsync(_alfa, new DateOnly(2026, 6, 1), hour, 1m, 60, 60m);
        await SeedEndedAsync(_beta, new DateOnly(2026, 6, 30), hour, 2m, 60, 60m);
        await SeedEndedAsync(_alfa, new DateOnly(2026, 5, 31), hour, 100m, 60, 60m);
        await SeedEndedAsync(_alfa, new DateOnly(2026, 7, 1), hour, 100m, 60, 60m);
        await new TripSeeder(ConnectionString).SaveAsync(TripSeeder.BuildPlanned(
            TripId.New(), _mario, _alfa.Id, _tractor.Id, null, null, null, NowUtc, FakeCurrentUser.ActorId));
        await new TripSeeder(ConnectionString).SaveAsync(TripSeeder.BuildInProgress(
            TripId.New(), _mario, _alfa.Id, _tractor.Id, null, null, null, new DateOnly(2026, 6, 15),
            new TimeOnly(8, 0), NowUtc, FakeCurrentUser.ActorId));

        // Act
        using var workbook = await WorkbookAsync();

        // Assert
        var sheet = workbook.Worksheet("Viaggi");
        sheet.LastRowUsed()!.RowNumber().ShouldBe(3);
        sheet.Cell(2, 17).GetValue<decimal>().ShouldBe(1m);
        sheet.Cell(3, 17).GetValue<decimal>().ShouldBe(2m);
    }

    [Fact]
    public async Task Get_PerClienteHoldsTheRowsAndTotalsOfTheStatementsRead()
    {
        // Arrange
        await SeedMixedAsync();
        await using var factory = CreateFactory();
        var client = TestCaller.WithRole("BackOffice").ApplyTo(factory.CreateClient());
        var read = await client.GetFromJsonAsync<JsonElement>(StatementsUrl + June, Ct);

        // Act
        using var workbook = await WorkbookAsync();

        // Assert
        var sheet = workbook.Worksheet("Per cliente");
        var expected = read.GetProperty("rows").EnumerateArray().Append(read.GetProperty("totals")).ToList();
        sheet.LastRowUsed()!.RowNumber().ShouldBe(expected.Count + 1);
        Text(sheet, 1, 1).ShouldBe("Cliente");
        Text(sheet, 1, 10).ShouldBe("Importo");

        for (var i = 0; i < expected.Count; i++)
        {
            var row = i + 2;
            var item = expected[i];
            var customer = item.GetProperty("customer");
            Text(sheet, row, 1).ShouldBe(customer.ValueKind == JsonValueKind.Null ? "Totale" : customer.GetProperty("companyName").GetString()!);
            sheet.Cell(row, 3).GetValue<int>().ShouldBe(item.GetProperty("trips").GetInt32());
            AmountCell(sheet, row, 4).ShouldBe(AmountOf(item, "byHour"));
            AmountCell(sheet, row, 5).ShouldBe(AmountOf(item, "byWeight"));
            AmountCell(sheet, row, 6).ShouldBe(AmountOf(item, "byDistance"));
            AmountCell(sheet, row, 7).ShouldBe(AmountOf(item, "byTrip"));
            sheet.Cell(row, 8).GetValue<int>().ShouldBe(item.GetProperty("nightTrips").GetInt32());
            AmountCell(sheet, row, 9).ShouldBe(AmountOf(item, "nightAmount"));
            AmountCell(sheet, row, 10).ShouldBe(AmountOf(item, "amount"));
            sheet.Cell(row, 11).GetValue<int>().ShouldBe(item.GetProperty("openIssues").GetInt32());
        }

        // The page's numbers, spelled out: Alfa 450, Beta 517.40, 967.40 in all; the totals row is last.
        Text(sheet, expected.Count + 1, 1).ShouldBe("Totale");
        AmountCell(sheet, expected.Count + 1, 10).ShouldBe(967.40m);
        sheet.Cell(expected.Count + 1, 3).GetValue<int>().ShouldBe(5);
        sheet.Cell(2, 10).Style.NumberFormat.Format.ShouldBe("#,##0.00 \"€\"");
    }

    private static decimal? AmountCell(IXLWorksheet sheet, int row, int column) =>
        sheet.Cell(row, column).IsEmpty() ? null : sheet.Cell(row, column).GetValue<decimal>();

    private static decimal? AmountOf(JsonElement item, string property) =>
        item.GetProperty(property).ValueKind == JsonValueKind.Null ? null : item.GetProperty(property).GetDecimal();

    [Theory]
    [InlineData("?from=2026-06-01&to=2026-06-30", "Viaggi giugno 2026.xlsx")]
    [InlineData("?from=2026-06-01&to=2026-06-15", "Viaggi dal 01-06-2026 al 15-06-2026.xlsx")]
    public async Task Get_IsAnXlsxFileNamedAfterThePeriod(string query, string fileName)
    {
        // Arrange
        await SeedMixedAsync();

        // Act
        using var response = await GetAsync("BackOffice", query);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.ShouldBe(XlsxContentType);
        response.Content.Headers.ContentDisposition!.DispositionType.ShouldBe("attachment");
        response.Content.Headers.ContentDisposition.FileNameStar.ShouldBe(fileName);
        response.Content.Headers.ContentDisposition.FileName.ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public async Task Get_AnEmptyPeriod_HasTheTwoSheetsWithTheirHeadersOnly()
    {
        // Arrange: a trip outside the period.
        await SeedEndedAsync(_alfa, new DateOnly(2026, 7, 10), RegistryContracts.TripMeasureKind.StartAndEnd, 10m, 60, 10m);

        // Act
        using var workbook = await WorkbookAsync();

        // Assert
        workbook.Worksheets.Select(w => w.Name).ShouldBe(["Viaggi", "Per cliente"]);
        workbook.Worksheet("Viaggi").LastRowUsed()!.RowNumber().ShouldBe(1);
        workbook.Worksheet("Per cliente").LastRowUsed()!.RowNumber().ShouldBe(1);
        Text(workbook.Worksheet("Viaggi"), 1, 1).ShouldBe("N.");
        Text(workbook.Worksheet("Per cliente"), 1, 1).ShouldBe("Cliente");
    }

    [Theory]
    [InlineData("")]
    [InlineData("?from=2026-06-01")]
    [InlineData("?to=2026-06-30")]
    [InlineData("?from=2026-06-30&to=2026-06-01")]
    public async Task Get_AMissingBoundOrAFromAfterTheTo_Returns400WithErrors(string query)
    {
        // Act
        using var response = await GetAsync("BackOffice", query);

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
        // Act
        using var response = await GetAsync(role, June);

        // Assert
        response.StatusCode.ShouldBe(expected);
    }
}
