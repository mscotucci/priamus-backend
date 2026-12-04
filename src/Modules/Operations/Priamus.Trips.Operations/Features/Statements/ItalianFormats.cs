using System.Globalization;
using Priamus.Trips.Operations.Features.ListTripLocations;
using Priamus.Trips.Registry.Contracts;
using TripMeasureKind = Priamus.Trips.Operations.Domain.Trips.TripMeasureKind;
using TripMinimumKind = Priamus.Trips.Operations.Domain.Trips.TripMinimumKind;

namespace Priamus.Trips.Operations.Features.Statements;

/// <summary>
/// The Italian texts of the exported files, made without relying on the system culture: numbers with "." for
/// groups and "," for decimals, dates as <c>dd/MM/yyyy</c>, the month names in Italian.
/// </summary>
internal static class ItalianFormats
{
    private static readonly string[] MonthNames =
    [
        "gennaio", "febbraio", "marzo", "aprile", "maggio", "giugno",
        "luglio", "agosto", "settembre", "ottobre", "novembre", "dicembre",
    ];

    private static readonly NumberFormatInfo Numbers = new()
    {
        NumberGroupSeparator = ".",
        NumberDecimalSeparator = ",",
        NumberGroupSizes = [3],
    };

    /// <summary>The name of <paramref name="month"/> (1 to 12): "novembre".</summary>
    public static string MonthName(int month) => MonthNames[month - 1];

    /// <summary>The day as "01/11/2026".</summary>
    public static string Date(DateOnly day) => day.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    /// <summary>The amount as "1.234,50 €".</summary>
    public static string Amount(decimal amount) => $"{Number(amount)} €";

    /// <summary>
    /// What a trip measured: "5 h 30 min", "4 h" or "45 min" by hour, "3.520 kg" by weight, "120 km" by
    /// distance, "1 viaggio" by trip. <paramref name="quantity"/> is minutes, kilograms or kilometres.
    /// </summary>
    public static string Measure(TripMeasureKind measure, int? quantity) => measure switch
    {
        TripMeasureKind.StartAndEnd => Duration(quantity ?? 0),
        TripMeasureKind.Weight => $"{(quantity ?? 0).ToString("N0", Numbers)} kg",
        TripMeasureKind.Distance => $"{(quantity ?? 0).ToString("N0", Numbers)} km",
        _ => "1 viaggio",
    };

    /// <summary>The price used as "40,00 €/h", "120,00 €/ton", "1,20 €/km" or, by trip, "95,00 €".</summary>
    public static string Rate(TripMeasureKind measure, decimal unitPrice) => measure switch
    {
        TripMeasureKind.StartAndEnd => $"{Amount(unitPrice)}/h",
        TripMeasureKind.Weight => $"{Amount(unitPrice)}/ton",
        TripMeasureKind.Distance => $"{Amount(unitPrice)}/km",
        _ => Amount(unitPrice),
    };

    /// <summary>
    /// The note of a trip priced by the contract's minimum: "minimo 2 h", "minimo 0,5 ton" or "minimo 3 km" for a
    /// tiered overage (its threshold, up to two decimals), "minimo 80,00 €" for a fixed minimum; <c>null</c> when
    /// the minimum did not apply.
    /// </summary>
    public static string? MinimumNote(
        bool applied, TripMinimumKind kind, TripMeasureKind measure, decimal? threshold, decimal? amount) =>
        applied
            ? kind switch
            {
                TripMinimumKind.TieredOverage => $"minimo {(threshold ?? 0).ToString("0.##", Numbers)} {ThresholdUnit(measure)}",
                TripMinimumKind.FixedMinimum => $"minimo {Amount(amount ?? 0)}",
                _ => null,
            }
            : null;

    /// <summary>The pricing mode as "A ore", "A peso", "A km" or "A viaggio".</summary>
    public static string Mode(TripMeasureKind measure) => measure switch
    {
        TripMeasureKind.StartAndEnd => "A ore",
        TripMeasureKind.Weight => "A peso",
        TripMeasureKind.Distance => "A km",
        _ => "A viaggio",
    };

    /// <summary>The driver as "F. Esposito".</summary>
    public static string Driver(TripDriverName driver) => $"{driver.FirstName[..1]}. {driver.LastName}";

    /// <summary>The places as "Partenza → Consegna", one name when only one is known, "—" with none.</summary>
    public static string Places(TripLocationDto? pickup, TripLocationDto? delivery) => (pickup, delivery) switch
    {
        ({ } p, { } d) => $"{p.Name} → {d.Name}",
        ({ } p, null) => p.Name,
        (null, { } d) => d.Name,
        _ => "—",
    };

    /// <summary>A number with two decimals and a group separator: "1.234,50".</summary>
    public static string Number(decimal value) => value.ToString("N2", Numbers);

    private static string ThresholdUnit(TripMeasureKind measure) => measure switch
    {
        TripMeasureKind.Weight => "ton",
        TripMeasureKind.Distance => "km",
        _ => "h",
    };

    private static string Duration(int minutes) => (minutes / 60, minutes % 60) switch
    {
        (0, var min) => $"{min} min",
        (var hours, 0) => $"{hours} h",
        (var hours, var min) => $"{hours} h {min} min",
    };
}
