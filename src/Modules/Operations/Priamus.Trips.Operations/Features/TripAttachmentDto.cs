using Priamus.Trips.Operations.Domain.Attachments;

namespace Priamus.Trips.Operations.Features;

/// <summary>A file attached to a document of a trip.</summary>
/// <param name="Id">The attachment's identifier, chosen by the client.</param>
/// <param name="FileKind">Photo (JPEG) or PDF, told from the file's first bytes.</param>
/// <param name="AddedAt">When the attachment was added (UTC).</param>
public sealed record TripAttachmentDto(Guid Id, AttachmentFileKind FileKind, DateTime AddedAt)
{
    /// <summary>The DTO of <paramref name="attachment"/>.</summary>
    /// <param name="attachment">The attachment.</param>
    internal static TripAttachmentDto From(TripAttachment attachment)
    {
        ArgumentNullException.ThrowIfNull(attachment);

        return new(attachment.Id.Value, attachment.FileKind, attachment.AddedAt);
    }
}
