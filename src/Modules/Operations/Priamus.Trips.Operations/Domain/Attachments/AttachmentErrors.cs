using Priamus.Trips.SharedKernel.Results;

namespace Priamus.Trips.Operations.Domain.Attachments;

/// <summary>Errors of the attachments of a trip.</summary>
/// <remarks>Codes follow the <c>Operations.Attachment.{ErrorName}</c> PascalCase convention.</remarks>
public static class AttachmentErrors
{
    /// <summary>
    /// The trip or the attachment is unknown, or the trip is another driver's or out of the window: all
    /// answer alike, so nothing tells a trip that exists from one that does not.
    /// </summary>
    public static readonly Error NotFound = Error.NotFound(
        "Operations.Attachment.NotFound",
        "The attachment was not found.");

    /// <summary>The document named is not one a file can be attached to.</summary>
    public static readonly Error InvalidDocument = Error.Validation(
        "Operations.Attachment.InvalidDocument",
        "The document is not valid.");

    /// <summary>The file is neither a JPEG photo nor a PDF.</summary>
    public static readonly Error UnsupportedFile = Error.Domain(
        "Operations.Attachment.UnsupportedFile",
        "Only photos or PDFs can be attached.");

    /// <summary>The file is larger than the limit; the message argument is the limit in MB.</summary>
    public static readonly Error TooLarge = Error.Domain(
        "Operations.Attachment.TooLarge",
        "The file is too large.");

    /// <summary>The trip already has the most attachments; the message argument is that number.</summary>
    public static readonly Error TooMany = Error.Domain(
        "Operations.Attachment.TooMany",
        "The trip has reached the maximum number of files.");
}
