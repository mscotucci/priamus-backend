namespace Priamus.Trips.Operations.Domain.Attachments;

/// <summary>Strongly-typed identifier of a <see cref="TripAttachment"/>; the client generates it.</summary>
/// <param name="Value">The underlying <see cref="Guid"/> value.</param>
public readonly record struct TripAttachmentId(Guid Value)
{
    /// <inheritdoc />
    public override string ToString() => Value.ToString();
}
