using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;
using Priamus.Trips.Operations.Infrastructure.Pdf;

namespace Priamus.Trips.Operations.Features.GetStatementPdf;

/// <summary>
/// Lays a <see cref="StatementDocument"/> out as an A4 landscape PDF in Manrope: the heading, the table of
/// trips with its header repeated on every page, the totals after the last trip and "Pagina n di m" at the
/// foot of every page.
/// </summary>
internal static class StatementPdfRenderer
{
    // Widths in cm, 26.7 in all: A4 landscape (29.7) less two margins of 1.5.
    private static readonly double[] ColumnWidths = [1.3, 2.0, 5.6, 2.6, 2.2, 2.2, 2.4, 3.0, 2.3, 3.1];
    private static readonly bool[] RightAligned = [true, false, false, false, false, false, true, true, true, true];

    private static readonly Color Ink = Color.FromRgb(0x1F, 0x29, 0x37);
    private static readonly Color Muted = Color.FromRgb(0x6B, 0x72, 0x80);
    private static readonly Color Line = Color.FromRgb(0xD1, 0xD5, 0xDB);
    private static readonly Color Head = Color.FromRgb(0xF3, 0xF4, 0xF6);

    /// <summary>Renders the document, in the embedded Manrope faces: PDFsharp never looks for a system font.</summary>
    public static byte[] Render(StatementDocument statement)
    {
        ManropeFontResolver.Register();

        var document = new Document();
        var normal = document.Styles[StyleNames.Normal]!;
        normal.Font.Name = ManropeFontResolver.Family;
        normal.Font.Size = 8;
        normal.Font.Color = Ink;

        var section = document.AddSection();
        section.PageSetup.PageFormat = PageFormat.A4;
        section.PageSetup.Orientation = Orientation.Landscape;
        section.PageSetup.LeftMargin = Unit.FromCentimeter(1.5);
        section.PageSetup.RightMargin = Unit.FromCentimeter(1.5);
        section.PageSetup.TopMargin = Unit.FromCentimeter(1.5);
        section.PageSetup.BottomMargin = Unit.FromCentimeter(1.8);
        section.PageSetup.FooterDistance = Unit.FromCentimeter(0.8);

        AddFooter(section);
        AddHeading(section, statement);
        AddTrips(section, statement);
        AddTotals(section, statement);

        var renderer = new PdfDocumentRenderer { Document = document };
        renderer.RenderDocument();
        using var stream = new MemoryStream();
        renderer.PdfDocument.Save(stream, false);

        return stream.ToArray();
    }

    private static void AddFooter(Section section)
    {
        var footer = section.Footers.Primary.AddParagraph();
        footer.Format.Alignment = ParagraphAlignment.Right;
        footer.Format.Font.Size = 8;
        footer.Format.Font.Color = Muted;
        footer.AddText("Pagina ");
        footer.AddPageField();
        footer.AddText(" di ");
        footer.AddNumPagesField();
    }

    private static void AddHeading(Section section, StatementDocument statement)
    {
        var brand = section.AddParagraph("PRIAMUS");
        brand.Format.Font.Size = 8;
        brand.Format.Font.Bold = true;
        brand.Format.Font.Color = Muted;

        var title = section.AddParagraph(statement.Title);
        title.Format.Font.Size = 18;
        title.Format.Font.Bold = true;
        title.Format.SpaceAfter = Unit.FromPoint(4);

        var customer = section.AddParagraph();
        customer.Format.Font.Size = 10;
        customer.AddFormattedText(statement.Customer, TextFormat.Bold);
        if (statement.VatNumber is not null)
        {
            customer.AddText($" · {statement.VatNumber}");
        }

        var period = section.AddParagraph(statement.Period);
        period.Format.Font.Color = Muted;

        var generated = section.AddParagraph(statement.Generated);
        generated.Format.Font.Color = Muted;
        generated.Format.SpaceAfter = Unit.FromPoint(12);
    }

    private static void AddTrips(Section section, StatementDocument statement)
    {
        var table = section.AddTable();
        table.Borders.Color = Line;
        table.Borders.Width = 0.5;
        table.Borders.Left.Visible = false;
        table.Borders.Right.Visible = false;
        table.Borders.Top.Visible = false;
        table.Rows.LeftIndent = 0;

        for (var i = 0; i < ColumnWidths.Length; i++)
        {
            var column = table.AddColumn(Unit.FromCentimeter(ColumnWidths[i]));
            column.Format.Alignment = RightAligned[i] ? ParagraphAlignment.Right : ParagraphAlignment.Left;
        }

        var header = table.AddRow();
        header.HeadingFormat = true;
        header.Shading.Color = Head;
        header.Format.Font.Bold = true;
        header.Format.Font.Size = 7;
        header.TopPadding = 3;
        header.BottomPadding = 3;
        for (var i = 0; i < StatementDocument.Headers.Count; i++)
        {
            header.Cells[i].AddParagraph(StatementDocument.Headers[i]);
        }

        foreach (var trip in statement.Rows)
        {
            var row = table.AddRow();
            row.TopPadding = 3;
            row.BottomPadding = 3;
            row.VerticalAlignment = VerticalAlignment.Center;
            string[] cells =
            [
                trip.Number, trip.Date, trip.Places, trip.Driver, trip.Vehicle, trip.Trailer, trip.Measure, trip.Rate,
                trip.CallFee, trip.Amount,
            ];
            for (var i = 0; i < cells.Length; i++)
            {
                var paragraph = row.Cells[i].AddParagraph();
                var text = paragraph.AddFormattedText(cells[i], i == cells.Length - 1 ? TextFormat.Bold : TextFormat.NotBold);
                if (cells[i] == "—")
                {
                    text.Color = Muted;
                }
            }

            if (trip.MinimumNote is not null)
            {
                var note = row.Cells[^1].AddParagraph(trip.MinimumNote);
                note.Format.Font.Size = 6.5;
                note.Format.Font.Color = Muted;
            }
        }
    }

    private static void AddTotals(Section section, StatementDocument statement)
    {
        var heading = section.AddParagraph("Totali del periodo");
        heading.Format.Font.Size = 12;
        heading.Format.Font.Bold = true;
        heading.Format.SpaceBefore = Unit.FromPoint(16);
        heading.Format.SpaceAfter = Unit.FromPoint(6);
        heading.Format.KeepWithNext = true;

        var table = section.AddTable();
        table.Rows.LeftIndent = 0;
        table.AddColumn(Unit.FromCentimeter(5));
        table.AddColumn(Unit.FromCentimeter(7));
        table.Columns[1].Format.Alignment = ParagraphAlignment.Right;

        for (var i = 0; i < statement.Totals.Count; i++)
        {
            var total = statement.Totals[i];
            var row = table.AddRow();
            row.TopPadding = 2;
            row.BottomPadding = 2;
            row.Format.KeepWithNext = i < statement.Totals.Count - 1;
            row.Cells[0].AddParagraph(total.Label).Format.Font.Color = Muted;
            var value = row.Cells[1].AddParagraph(total.Value);
            if (i == statement.Totals.Count - 1)
            {
                value.Format.Font.Bold = true;
                value.Format.Font.Size = 10;
            }
        }
    }
}
