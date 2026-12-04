using System.Globalization;
using Priamus.Trips.Operations.Features.Statements;
using TripMeasureKind = Priamus.Trips.Operations.Domain.Trips.TripMeasureKind;

namespace Priamus.Trips.Operations.Features.GetStatementPdf;

/// <summary>One trip of the statement, as the texts of its row.</summary>
/// <param name="Number">The trip number, "—" when it has none.</param>
/// <param name="Date">The trip day, "03/11/2026".</param>
/// <param name="Places">"Partenza → Consegna", one name, or "—".</param>
/// <param name="Driver">"F. Esposito".</param>
/// <param name="Vehicle">The licence plate of the tractor or standalone vehicle.</param>
/// <param name="Trailer">The licence plate of the trailer, "—" when none.</param>
/// <param name="Measure">"5 h 30 min", "3.520 kg", "120 km" or "1 viaggio".</param>
/// <param name="Rate">The price used, "40,00 €/h"; followed by " notte" when priced at the night price.</param>
/// <param name="CallFee">The night call fee, "—" when none.</param>
/// <param name="Amount">The amount of the trip.</param>
/// <param name="MinimumNote">"minimo 2 h" under the amount when the contract's minimum applied; otherwise <c>null</c>.</param>
internal sealed record StatementDocumentRow(
    string Number,
    string Date,
    string Places,
    string Driver,
    string Vehicle,
    string Trailer,
    string Measure,
    string Rate,
    string CallFee,
    string Amount,
    string? MinimumNote);

/// <summary>A line of the totals at the foot of the statement.</summary>
/// <param name="Label">What is summed: "Viaggi", "A ore", "Di cui notte", "Importo totale".</param>
/// <param name="Value">The figure as text.</param>
internal sealed record StatementTotal(string Label, string Value);

/// <summary>
/// What goes on the pages of a customer's PDF statement, as texts: the heading, one row per trip and the
/// totals. The renderer only lays it out, so what the file says is checked here without rendering.
/// </summary>
/// <param name="Title">"Rendiconto viaggi".</param>
/// <param name="Customer">The name of the customer.</param>
/// <param name="VatNumber">"P.IVA 00123450687"; <c>null</c> when the customer has none.</param>
/// <param name="Period">"Periodo: …" with the period and what it selects.</param>
/// <param name="Generated">"Generato il 03/12/2026".</param>
/// <param name="Rows">The trips, by trip day then number.</param>
/// <param name="Totals">The totals after the last trip.</param>
internal sealed record StatementDocument(
    string Title,
    string Customer,
    string? VatNumber,
    string Period,
    string Generated,
    IReadOnlyList<StatementDocumentRow> Rows,
    IReadOnlyList<StatementTotal> Totals)
{
    /// <summary>The column headers of the table of trips.</summary>
    public static readonly IReadOnlyList<string> Headers =
    [
        "N.", "Data", "Luoghi", "Autista", "Motrice", "Rimorchio", "Misura", "Tariffa", "Chiamata notturna", "Importo",
    ];

    /// <summary>
    /// Builds the document of one customer from its <paramref name="lines"/> (already by trip day, then
    /// number). The totals list "Viaggi", the pricing modes the customer has, "Di cui notte" when the
    /// customer has a night-priced trip, and "Importo totale". An open issue is not shown: nothing in the document tells it.
    /// </summary>
    public static StatementDocument Of(IReadOnlyList<StatementLine> lines, DateOnly from, DateOnly to, DateOnly today)
    {
        var customer = lines[0].Customer;
        var bounds = $"({ItalianFormats.Date(from)} – {ItalianFormats.Date(to)})";
        var period = StatementPeriod.IsMonth(from, to)
            ? $"{StatementPeriod.Name(from, to)} {bounds}"
            : StatementPeriod.Name(from, to);

        var totals = new List<StatementTotal> { new("Viaggi", lines.Count.ToString(CultureInfo.InvariantCulture)) };
        foreach (var measure in new[] { TripMeasureKind.StartAndEnd, TripMeasureKind.Weight, TripMeasureKind.Distance, TripMeasureKind.StartOnly })
        {
            var ofMode = lines.Where(l => l.Measure == measure).ToList();
            if (ofMode.Count > 0)
            {
                totals.Add(new(ItalianFormats.Mode(measure), ItalianFormats.Amount(ofMode.Sum(l => l.Total))));
            }
        }

        var night = lines.Where(l => l.IsNight).ToList();
        if (night.Count > 0)
        {
            totals.Add(new("Di cui notte", $"{night.Count} {(night.Count == 1 ? "viaggio" : "viaggi")} · {ItalianFormats.Amount(night.Sum(l => l.Total))}"));
        }

        totals.Add(new("Importo totale", ItalianFormats.Amount(lines.Sum(l => l.Total))));

        return new StatementDocument(
            "Rendiconto viaggi",
            customer.CompanyName,
            customer.VatNumber is { } vat ? $"P.IVA {vat}" : null,
            $"Periodo: {period} · viaggi conclusi, per giorno del viaggio",
            $"Generato il {ItalianFormats.Date(today)}",
            [.. lines.Select(Row)],
            totals);
    }

    private static StatementDocumentRow Row(StatementLine line) => new(
        line.Number?.ToString(CultureInfo.InvariantCulture) ?? "—",
        ItalianFormats.Date(line.Day),
        ItalianFormats.Places(line.Pickup, line.Delivery),
        ItalianFormats.Driver(line.Driver),
        line.Vehicle.LicensePlate,
        line.Trailer?.LicensePlate ?? "—",
        ItalianFormats.Measure(line.Measure, line.Quantity),
        ItalianFormats.Rate(line.Measure, line.UnitPrice) + (line.IsNight ? " notte" : string.Empty),
        line.NightCallFee is { } fee ? ItalianFormats.Amount(fee) : "—",
        ItalianFormats.Amount(line.Total),
        ItalianFormats.MinimumNote(line.MinimumApplied, line.MinimumKind, line.Measure, line.MinimumThreshold, line.MinimumAmount));
}
