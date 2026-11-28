namespace Priamus.Trips.Operations.Domain.Attachments;

/// <summary>
/// Which of the three trip documents a trip requires, and in what order a driver is shown them: the required
/// ones first, then the others, each group as in <see cref="TripDocument"/>.
/// </summary>
public static class TripDocumentLayout
{
    /// <summary>
    /// The trip documents among <paramref name="requiredNames"/>, as in <see cref="TripDocument"/>. A name that
    /// is not a trip document (the daily summary, or one the Registry adds later) is left out.
    /// </summary>
    /// <param name="requiredNames">The names of the documents a contract requires.</param>
    public static IReadOnlyList<TripDocument> Required(IEnumerable<string> requiredNames)
    {
        ArgumentNullException.ThrowIfNull(requiredNames);

        var names = requiredNames.ToHashSet(StringComparer.Ordinal);
        return [.. Enum.GetValues<TripDocument>().Where(d => names.Contains(d.ToString()))];
    }

    /// <summary>
    /// The three trip documents, the ones among <paramref name="requiredNames"/> first, each marked as required
    /// or not.
    /// </summary>
    /// <param name="requiredNames">The names of the documents a contract requires.</param>
    public static IReadOnlyList<(TripDocument Document, bool Required)> Order(IEnumerable<string> requiredNames)
    {
        var required = Required(requiredNames);
        return
        [
            .. required.Select(d => (d, true)),
            .. Enum.GetValues<TripDocument>().Except(required).Select(d => (d, false)),
        ];
    }
}
