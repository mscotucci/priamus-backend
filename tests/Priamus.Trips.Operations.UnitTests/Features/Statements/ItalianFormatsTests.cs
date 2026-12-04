using Priamus.Trips.Operations.Features.ListTripLocations;
using Priamus.Trips.Operations.Features.Statements;
using Priamus.Trips.Registry.Contracts;
using Shouldly;
using Xunit;
using TripMeasureKind = Priamus.Trips.Operations.Domain.Trips.TripMeasureKind;
using TripMinimumKind = Priamus.Trips.Operations.Domain.Trips.TripMinimumKind;

namespace Priamus.Trips.Operations.UnitTests.Features.Statements;

public sealed class ItalianFormatsTests
{
    private static readonly TripLocationDto Pickup = new(Guid.NewGuid(), "Deposito", "Bari");
    private static readonly TripLocationDto Delivery = new(Guid.NewGuid(), "Cantiere", "Lecce");

    [Theory]
    [InlineData(TripMeasureKind.StartAndEnd, 330, "5 h 30 min")]
    [InlineData(TripMeasureKind.StartAndEnd, 240, "4 h")]
    [InlineData(TripMeasureKind.StartAndEnd, 45, "45 min")]
    [InlineData(TripMeasureKind.Weight, 3520, "3.520 kg")]
    [InlineData(TripMeasureKind.Distance, 120, "120 km")]
    [InlineData(TripMeasureKind.StartOnly, null, "1 viaggio")]
    public void Measure_IsTold_AsTheTripListDoes(TripMeasureKind measure, int? quantity, string expected)
    {
        ItalianFormats.Measure(measure, quantity).ShouldBe(expected);
    }

    [Theory]
    [InlineData(TripMeasureKind.StartAndEnd, 40, "40,00 €/h")]
    [InlineData(TripMeasureKind.Weight, 120, "120,00 €/ton")]
    [InlineData(TripMeasureKind.Distance, 1.2, "1,20 €/km")]
    [InlineData(TripMeasureKind.StartOnly, 95, "95,00 €")]
    public void Rate_CarriesItsUnit(TripMeasureKind measure, double price, string expected)
    {
        ItalianFormats.Rate(measure, (decimal)price).ShouldBe(expected);
    }

    [Fact]
    public void Amount_GroupsThousandsWithADotAndSplitsDecimalsWithAComma()
    {
        ItalianFormats.Amount(1234.5m).ShouldBe("1.234,50 €");
    }

    [Fact]
    public void Date_IsDayMonthYear()
    {
        ItalianFormats.Date(new DateOnly(2026, 11, 5)).ShouldBe("05/11/2026");
    }

    [Fact]
    public void Driver_IsTheInitialAndTheLastName()
    {
        ItalianFormats.Driver(new TripDriverName(Guid.NewGuid(), "Francesco", "Esposito")).ShouldBe("F. Esposito");
    }

    [Fact]
    public void Places_AreBothOrOneOrNone()
    {
        ItalianFormats.Places(Pickup, Delivery).ShouldBe("Deposito → Cantiere");
        ItalianFormats.Places(Pickup, null).ShouldBe("Deposito");
        ItalianFormats.Places(null, Delivery).ShouldBe("Cantiere");
        ItalianFormats.Places(null, null).ShouldBe("—");
    }

    [Fact]
    public void MonthName_IsItalianForAllTwelveMonths()
    {
        Enumerable.Range(1, 12).Select(ItalianFormats.MonthName).ShouldBe(
        [
            "gennaio", "febbraio", "marzo", "aprile", "maggio", "giugno",
            "luglio", "agosto", "settembre", "ottobre", "novembre", "dicembre",
        ]);
    }

    [Theory]
    [InlineData(true, TripMinimumKind.TieredOverage, TripMeasureKind.StartAndEnd, 2.0, null, "minimo 2 h")]
    [InlineData(true, TripMinimumKind.TieredOverage, TripMeasureKind.Weight, 0.5, null, "minimo 0,5 ton")]
    [InlineData(true, TripMinimumKind.TieredOverage, TripMeasureKind.Distance, 12.25, null, "minimo 12,25 km")]
    [InlineData(true, TripMinimumKind.FixedMinimum, TripMeasureKind.StartOnly, null, 80.0, "minimo 80,00 €")]
    [InlineData(false, TripMinimumKind.TieredOverage, TripMeasureKind.StartAndEnd, 2.0, null, null)]
    [InlineData(false, TripMinimumKind.FixedMinimum, TripMeasureKind.StartOnly, null, 80.0, null)]
    public void MinimumNote_SaysWhichMinimumApplied_OnlyWhenItDid(
        bool applied, TripMinimumKind kind, TripMeasureKind measure, double? threshold, double? amount, string? expected)
    {
        ItalianFormats.MinimumNote(applied, kind, measure, (decimal?)threshold, (decimal?)amount).ShouldBe(expected);
    }
}
