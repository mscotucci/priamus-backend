namespace Priamus.Trips.Operations.Domain.Attachments;

/// <summary>The kind of file an attachment keeps, told from its first bytes.</summary>
public enum AttachmentFileKind
{
    /// <summary>A photo, as JPEG.</summary>
    Jpeg,

    /// <summary>A PDF.</summary>
    Pdf,
}
