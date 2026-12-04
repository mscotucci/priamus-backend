using ClosedXML.Excel;
using Priamus.Trips.Operations.Features.ListStatements;
using Priamus.Trips.Operations.Features.Statements;
using Priamus.Trips.SharedKernel.Results;

namespace Priamus.Trips.Operations.Features.ExportStatementsExcel;

/// <summary>The .xlsx file of the statements of a period and the name it downloads as.</summary>
/// <param name="Content">The bytes of the workbook.</param>
/// <param name="FileName">The file name, "Viaggi <c>period</c>.xlsx".</param>
internal sealed record StatementsExcelFile(byte[] Content, string FileName);

/// <summary>
/// Handles <c>GET /api/operations/backoffice/statements/excel</c>: a workbook of two sheets, "Viaggi" with
/// every ended trip of the period and "Per cliente" with the statements read, total row included.
/// </summary>
internal sealed class ExportStatementsExcelHandler
{
    private const string AmountFormat = "#,##0.00 \"€\"";
    private const string CountFormat = "#,##0";

    private static readonly string[] TripHeaders =
    [
        "N.", "Data", "Cliente", "P.IVA", "Luoghi", "Autista", "Motrice", "Rimorchio", "Modalità", "Ore", "Kg", "Km",
        "Tariffa", "Notte", "Chiamata notturna", "Minimo applicato", "Importo", "Documenti mancanti",
    ];

    private static readonly string[] CustomerHeaders =
    [
        "Cliente", "P.IVA", "Viaggi", "A ore", "A peso", "A km", "A viaggio", "Viaggi di notte", "Importo notte",
        "Importo", "Viaggi con documenti mancanti",
    ];

    private readonly ListStatementsHandler _statements;
    private readonly StatementLinesHandler _lines;

    public ExportStatementsExcelHandler(ListStatementsHandler statements, StatementLinesHandler lines)
    {
        _statements = statements;
        _lines = lines;
    }

    /// <summary>
    /// Builds the workbook of the period. "Viaggi" has one row per ended trip of every customer, by trip day
    /// then number; "Per cliente" has the rows and totals of <see cref="ListStatementsHandler"/>. A period with
    /// no ended trip gives the two sheets with their headers only.
    /// </summary>
    public async Task<Result<StatementsExcelFile>> HandleAsync(
        ListStatementsRequest request,
        CancellationToken cancellationToken)
    {
        var statements = await _statements.HandleAsync(request, cancellationToken);
        if (statements.IsFailure)
        {
            return statements.Error;
        }

        var from = request.From!.Value;
        var to = request.To!.Value;
        var lines = await _lines.HandleAsync(from, to, null, cancellationToken);

        using var workbook = new XLWorkbook();
        WriteTrips(workbook.AddWorksheet("Viaggi"), lines);
        WriteCustomers(workbook.AddWorksheet("Per cliente"), statements.Value);

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);

        return new StatementsExcelFile(stream.ToArray(), StatementFileName.Excel(from, to));
    }

    private static void WriteTrips(IXLWorksheet sheet, IReadOnlyList<StatementLine> lines)
    {
        WriteHeaders(sheet, TripHeaders);

        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            var row = i + 2;

            if (line.Number is { } number)
            {
                sheet.Cell(row, 1).Value = number;
            }

            sheet.Cell(row, 2).Value = line.Day.ToDateTime(TimeOnly.MinValue);
            sheet.Cell(row, 2).Style.DateFormat.Format = "dd/mm/yyyy";
            sheet.Cell(row, 3).Value = line.Customer.CompanyName;
            sheet.Cell(row, 4).Value = line.Customer.VatNumber ?? string.Empty;
            sheet.Cell(row, 5).Value = ItalianFormats.Places(line.Pickup, line.Delivery);
            sheet.Cell(row, 6).Value = ItalianFormats.Driver(line.Driver);
            sheet.Cell(row, 7).Value = line.Vehicle.LicensePlate;
            sheet.Cell(row, 8).Value = line.Trailer?.LicensePlate ?? string.Empty;
            sheet.Cell(row, 9).Value = ItalianFormats.Mode(line.Measure);

            if (line.Quantity is { } quantity)
            {
                switch (line.Measure)
                {
                    case Domain.Trips.TripMeasureKind.StartAndEnd:
                        SetNumber(sheet.Cell(row, 10), Math.Round(quantity / 60m, 2), "0.00");
                        break;
                    case Domain.Trips.TripMeasureKind.Weight:
                        SetNumber(sheet.Cell(row, 11), quantity, CountFormat);
                        break;
                    case Domain.Trips.TripMeasureKind.Distance:
                        SetNumber(sheet.Cell(row, 12), quantity, CountFormat);
                        break;
                }
            }

            SetNumber(sheet.Cell(row, 13), line.UnitPrice, AmountFormat);
            sheet.Cell(row, 14).Value = YesNo(line.IsNight);
            if (line.NightCallFee is { } fee)
            {
                SetNumber(sheet.Cell(row, 15), fee, AmountFormat);
            }

            sheet.Cell(row, 16).Value = YesNo(line.MinimumApplied);
            SetNumber(sheet.Cell(row, 17), line.Total, AmountFormat);
            sheet.Cell(row, 18).Value = YesNo(line.IsOpenIssue);
        }

        sheet.SheetView.FreezeRows(1);
        SetWidths(sheet, 8, 12, 30, 16, 40, 18, 12, 12, 12, 8, 10, 8, 14, 8, 18, 18, 14, 20);
    }

    private static void WriteCustomers(IXLWorksheet sheet, StatementsResponse statements)
    {
        WriteHeaders(sheet, CustomerHeaders);

        var rows = statements.Totals is { } totals ? [.. statements.Rows, totals] : statements.Rows;
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            var at = i + 2;
            var isTotal = row.Customer is null;

            sheet.Cell(at, 1).Value = row.Customer?.CompanyName ?? "Totale";
            sheet.Cell(at, 2).Value = row.Customer?.VatNumber ?? string.Empty;
            SetNumber(sheet.Cell(at, 3), row.Trips, CountFormat);
            SetNumber(sheet.Cell(at, 4), row.ByHour, AmountFormat);
            SetNumber(sheet.Cell(at, 5), row.ByWeight, AmountFormat);
            SetNumber(sheet.Cell(at, 6), row.ByDistance, AmountFormat);
            SetNumber(sheet.Cell(at, 7), row.ByTrip, AmountFormat);
            SetNumber(sheet.Cell(at, 8), row.NightTrips, CountFormat);
            SetNumber(sheet.Cell(at, 9), row.NightAmount, AmountFormat);
            SetNumber(sheet.Cell(at, 10), row.Amount, AmountFormat);
            SetNumber(sheet.Cell(at, 11), row.OpenIssues, CountFormat);

            if (isTotal)
            {
                sheet.Row(at).Style.Font.Bold = true;
            }
        }

        sheet.SheetView.FreezeRows(1);
        SetWidths(sheet, 30, 16, 10, 14, 14, 14, 14, 16, 14, 14, 28);
    }

    private static void WriteHeaders(IXLWorksheet sheet, string[] headers)
    {
        for (var i = 0; i < headers.Length; i++)
        {
            sheet.Cell(1, i + 1).Value = headers[i];
        }

        sheet.Row(1).Style.Font.Bold = true;
    }

    private static void SetNumber(IXLCell cell, decimal? value, string format)
    {
        if (value is { } number)
        {
            cell.Value = number;
            cell.Style.NumberFormat.Format = format;
        }
    }

    private static void SetWidths(IXLWorksheet sheet, params double[] widths)
    {
        for (var i = 0; i < widths.Length; i++)
        {
            sheet.Column(i + 1).Width = widths[i];
        }
    }

    private static string YesNo(bool value) => value ? "sì" : "no";
}
