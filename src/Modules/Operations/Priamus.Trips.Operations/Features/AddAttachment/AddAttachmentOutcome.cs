namespace Priamus.Trips.Operations.Features.AddAttachment;

/// <summary>What adding an attachment answered: the attachment, and whether this call created it.</summary>
/// <param name="Attachment">The attachment now kept.</param>
/// <param name="Created"><c>false</c> when the same id had already been added to the trip (a retry).</param>
internal sealed record AddAttachmentOutcome(TripAttachmentDto Attachment, bool Created);
