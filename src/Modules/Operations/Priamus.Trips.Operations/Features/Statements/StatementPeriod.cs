namespace Priamus.Trips.Operations.Features.Statements;

/// <summary>The name of the period of a statement.</summary>
internal static class StatementPeriod
{
    /// <summary>
    /// "novembre 2026" for a whole calendar month, otherwise "dal 01/11/2026 al 15/11/2026".
    /// </summary>
    public static string Name(DateOnly from, DateOnly to) =>
        IsMonth(from, to)
            ? $"{ItalianFormats.MonthName(from.Month)} {from.Year}"
            : $"dal {ItalianFormats.Date(from)} al {ItalianFormats.Date(to)}";

    /// <summary>
    /// The name of the period as part of a file name: the same as <see cref="Name"/>, with "-" in the dates
    /// ("dal 01-11-2026 al 15-11-2026"), as a file name cannot hold "/".
    /// </summary>
    public static string FileText(DateOnly from, DateOnly to) => Name(from, to).Replace('/', '-');

    /// <summary>Whether the period is a whole calendar month.</summary>
    public static bool IsMonth(DateOnly from, DateOnly to) =>
        from.Day == 1
        && to.Year == from.Year
        && to.Month == from.Month
        && to.Day == DateTime.DaysInMonth(from.Year, from.Month);
}
