namespace Priamus.Trips.Operations.Features.Statements;

/// <summary>The names of the files a statement downloads as.</summary>
internal static class StatementFileName
{
    private static readonly char[] Unusable = ['\\', '/', ':', '*', '?', '"', '<', '>', '|'];

    /// <summary>The file name with the characters a file name cannot hold dropped: <c>\ / : * ? " &lt; &gt; |</c> and control characters.</summary>
    public static string Clean(string name) =>
        string.Concat(name.Where(c => !char.IsControl(c) && !Unusable.Contains(c)));

    /// <summary>"Viaggi novembre 2026.xlsx", or "Viaggi dal 01-11-2026 al 15-11-2026.xlsx" for any other period.</summary>
    public static string Excel(DateOnly from, DateOnly to) =>
        Clean($"Viaggi {StatementPeriod.FileText(from, to)}.xlsx");

    /// <summary>
    /// "Rendiconto Comune di Penne novembre 2026.pdf", or "Rendiconto Comune di Penne dal 01-11-2026 al
    /// 15-11-2026.pdf" for any other period.
    /// </summary>
    public static string Pdf(string customer, DateOnly from, DateOnly to) =>
        Clean($"Rendiconto {customer} {StatementPeriod.FileText(from, to)}.pdf");
}
