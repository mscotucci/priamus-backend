using System.Text.RegularExpressions;
using Priamus.Trips.Operations.Domain.Trips;

namespace Priamus.Trips.Operations.Domain.Attachments;

/// <summary>
/// The key that addresses an attachment's file in the store (ADR 0018): <c>trips/{tripId:N}/{attachmentId:N}</c>,
/// made by the backend from the trip and the attachment, never from anything a user sent.
/// </summary>
public static partial class AttachmentKey
{
    /// <summary>Builds the key of the file of <paramref name="attachmentId"/> on <paramref name="tripId"/>.</summary>
    public static string For(TripId tripId, Guid attachmentId) =>
        $"trips/{tripId.Value:N}/{attachmentId:N}";

    /// <summary>Builds the key of the file of <paramref name="attachmentId"/> on <paramref name="tripId"/>.</summary>
    public static string For(TripId tripId, TripAttachmentId attachmentId) => For(tripId, attachmentId.Value);

    /// <summary>Whether <paramref name="key"/> has exactly the shape <see cref="For(TripId, Guid)"/> produces.</summary>
    public static bool IsValid(string? key) => key is not null && KeyShape().IsMatch(key);

    [GeneratedRegex(@"^trips/[0-9a-f]{32}/[0-9a-f]{32}\z", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex KeyShape();
}
