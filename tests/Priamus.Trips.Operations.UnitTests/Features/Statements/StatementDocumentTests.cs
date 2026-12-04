using System.Text;
using System.Text.RegularExpressions;
using Priamus.Trips.Operations.Features.GetStatementPdf;
using Priamus.Trips.Operations.Features.ListStatements;
using Priamus.Trips.Operations.Features.ListTripCustomers;
using Priamus.Trips.Operations.Features.ListTripLocations;
using Priamus.Trips.Operations.Features.Statements;
using Priamus.Trips.Registry.Contracts;
using Shouldly;
using Xunit;
using TripMeasureKind = Priamus.Trips.Operations.Domain.Trips.TripMeasureKind;
using TripMinimumKind = Priamus.Trips.Operations.Domain.Trips.TripMinimumKind;

namespace Priamus.Trips.Operations.UnitTests.Features.Statements;

public sealed class StatementDocumentTests
{
    private static readonly TripCustomerDto Customer = new(Guid.NewGuid(), "Comune di Penne", "00123450687");
    private static readonly TripDriverName Driver = new(Guid.NewGuid(), "Francesco", "Esposito");
    private static readonly TripVehicle Tractor = new(Guid.NewGuid(), "PE117MR", "Iveco", TripVehicleKind.Tractor, false);
    private static readonly TripVehicle Trailer = new(Guid.NewGuid(), "XA456ZZ", "Cisterna", TripVehicleKind.Trailer, false);
    private static readonly DateOnly Today = new(2026, 12, 3);
    private static readonly DateOnly From = new(2026, 11, 1);
    private static readonly DateOnly To = new(2026, 11, 30);

    private static StatementLine Line(
        TripMeasureKind measure = TripMeasureKind.StartAndEnd,
        int? quantity = 330,
        decimal unitPrice = 40m,
        decimal total = 220m,
        bool isNight = false,
        decimal? callFee = null,
        bool minimumApplied = false,
        TripMinimumKind minimumKind = TripMinimumKind.None,
        decimal? minimumAmount = null,
        decimal? minimumThreshold = null,
        bool isOpenIssue = false,
        long? number = 1201,
        TripVehicle? trailer = null,
        TripCustomerDto? customer = null) =>
        new(
            number,
            new DateOnly(2026, 11, 3),
            customer ?? Customer,
            new TripLocationDto(Guid.NewGuid(), "Magazzino comunale", "Penne"),
            new TripLocationDto(Guid.NewGuid(), "Frazione Pianella", "Pianella"),
            Driver,
            Tractor,
            trailer,
            measure,
            quantity,
            unitPrice,
            isNight,
            callFee,
            minimumApplied,
            minimumKind,
            minimumAmount,
            minimumThreshold,
            total,
            isOpenIssue);

    private static StatementDocument Of(params StatementLine[] lines) => StatementDocument.Of(lines, From, To, Today);

    [Fact]
    public void Of_HasTheHeadingOfAMonth_WithItsFirstAndLastDay()
    {
        var document = Of(Line());

        document.Title.ShouldBe("Rendiconto viaggi");
        document.Customer.ShouldBe("Comune di Penne");
        document.VatNumber.ShouldBe("P.IVA 00123450687");
        document.Period.ShouldBe("Periodo: novembre 2026 (01/11/2026 – 30/11/2026) · viaggi conclusi, per giorno del viaggio");
        document.Generated.ShouldBe("Generato il 03/12/2026");
    }

    [Fact]
    public void Of_HasTheRangeAsThePeriod_ForAnyOtherPeriod()
    {
        var document = StatementDocument.Of([Line(customer: Customer with { VatNumber = null })], From, new DateOnly(2026, 11, 15), Today);

        document.Period.ShouldBe("Periodo: dal 01/11/2026 al 15/11/2026 · viaggi conclusi, per giorno del viaggio");
        document.VatNumber.ShouldBeNull();
    }

    [Fact]
    public void Of_HasTheColumnsOfTheTable_AndOneRowPerTripInTheOrderGiven()
    {
        var document = Of(Line(number: 1201, trailer: Trailer), Line(number: null, measure: TripMeasureKind.StartOnly, quantity: null, unitPrice: 95m, total: 95m));

        StatementDocument.Headers.ShouldBe(
            ["N.", "Data", "Luoghi", "Autista", "Motrice", "Rimorchio", "Misura", "Tariffa", "Chiamata notturna", "Importo"]);
        document.Rows.Count.ShouldBe(2);
        document.Rows[0].ShouldBe(new StatementDocumentRow(
            "1201", "03/11/2026", "Magazzino comunale → Frazione Pianella", "F. Esposito", "PE117MR", "XA456ZZ",
            "5 h 30 min", "40,00 €/h", "—", "220,00 €", null));
        document.Rows[1].Number.ShouldBe("—");
        document.Rows[1].Trailer.ShouldBe("—");
        document.Rows[1].Measure.ShouldBe("1 viaggio");
        document.Rows[1].Rate.ShouldBe("95,00 €");
    }

    [Fact]
    public void Of_MarksTheRateOfANightTripAndShowsItsCallFee_OtherwiseADash()
    {
        var document = Of(
            Line(unitPrice: 65m, isNight: true, callFee: 50m, total: 245m, quantity: 180),
            Line(unitPrice: 40m, isNight: false, callFee: null));

        document.Rows[0].Rate.ShouldBe("65,00 €/h notte");
        document.Rows[0].CallFee.ShouldBe("50,00 €");
        document.Rows[1].Rate.ShouldBe("40,00 €/h");
        document.Rows[1].CallFee.ShouldBe("—");
    }

    [Fact]
    public void Of_PutsTheMinimumNoteUnderTheAmountOfATripPricedByIt()
    {
        var document = Of(
            Line(total: 80m, quantity: 75, minimumApplied: true, minimumKind: TripMinimumKind.TieredOverage, minimumThreshold: 2m),
            Line(total: 90m, quantity: 120, minimumApplied: false, minimumKind: TripMinimumKind.TieredOverage, minimumThreshold: 2m));

        document.Rows[0].MinimumNote.ShouldBe("minimo 2 h");
        document.Rows[1].MinimumNote.ShouldBeNull();
    }

    [Fact]
    public void Of_ListsInTheTotalsOnlyThePricingModesTheCustomerHas()
    {
        var document = Of(
            Line(total: 220m),
            Line(total: 160m, quantity: 240),
            Line(measure: TripMeasureKind.StartOnly, quantity: null, unitPrice: 95m, total: 95m, isNight: true, callFee: 5m));

        document.Totals.ShouldBe(
        [
            new StatementTotal("Viaggi", "3"),
            new StatementTotal("A ore", "380,00 €"),
            new StatementTotal("A viaggio", "95,00 €"),
            new StatementTotal("Di cui notte", "1 viaggio · 95,00 €"),
            new StatementTotal("Importo totale", "475,00 €"),
        ]);
    }

    [Fact]
    public void Of_SumsTheNightTripsOnTheirTotal_AndOmitsTheLineWhenThereAreNone()
    {
        var document = Of(
            Line(measure: TripMeasureKind.Weight, quantity: 3520, unitPrice: 120m, total: 1234.5m, isNight: true),
            Line(measure: TripMeasureKind.Distance, quantity: 120, unitPrice: 1.2m, total: 150m, isNight: true));

        document.Totals.Select(t => t.Label).ShouldBe(["Viaggi", "A peso", "A km", "Di cui notte", "Importo totale"]);
        document.Totals.Single(t => t.Label == "Di cui notte").Value.ShouldBe("2 viaggi · 1.384,50 €");
        Of(Line()).Totals.Select(t => t.Label).ShouldNotContain("Di cui notte");
    }

    [Fact]
    public void Of_DoesNotMarkATripWithAnOpenIssue()
    {
        var withIssue = Of(Line(isOpenIssue: true));
        var without = Of(Line(isOpenIssue: false));

        withIssue.Rows.ShouldBe(without.Rows);
        withIssue.Totals.ShouldBe(without.Totals);
        withIssue.Period.ShouldBe(without.Period);
    }

    [Fact]
    public void Render_IsAnA4LandscapePdf_WhoseTableSpansPages()
    {
        var document = Of([.. Enumerable.Range(0, 60).Select(i => Line(number: 1200 + i, trailer: i % 2 == 0 ? Trailer : null))]);

        var bytes = StatementPdfRenderer.Render(document);

        var text = Encoding.Latin1.GetString(bytes);
        text.ShouldStartWith("%PDF");
        Regex.Matches(text, @"/Type\s*/Page\b").Count.ShouldBeGreaterThan(1);
        // A4 landscape: 841.89 x 595.28 points.
        Regex.IsMatch(text, @"/MediaBox\s*\[\s*0\s+0\s+841\.8\d*\s+595\.2\d*\s*\]").ShouldBeTrue();
    }
}
