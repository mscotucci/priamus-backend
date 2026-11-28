using System.ComponentModel.DataAnnotations;

namespace Priamus.Trips.Operations.Application.Abstractions;

/// <summary>Which implementation of <see cref="IAttachmentStore"/> keeps the files.</summary>
public enum AttachmentStoreKind
{
    /// <summary>A folder on the local disk.</summary>
    Disk,
}

/// <summary>
/// Configuration of trip attachments. Bound from the "Operations:Attachments" section and validated on start.
/// </summary>
public sealed class AttachmentsOptions : IValidatableObject
{
    /// <summary>The store that keeps the files.</summary>
    public AttachmentStoreKind Store { get; set; } = AttachmentStoreKind.Disk;

    /// <summary>The folder of the <see cref="AttachmentStoreKind.Disk"/> store; required for it.</summary>
    public string DiskRoot { get; set; } = string.Empty;

    /// <summary>Largest file accepted, in bytes. Defaults to 10 MB.</summary>
    [Range(1, int.MaxValue)]
    public int MaxFileBytes { get; set; } = 10 * 1024 * 1024;

    /// <summary>Most attachments a trip can hold. Defaults to 20.</summary>
    [Range(1, int.MaxValue)]
    public int MaxPerTrip { get; set; } = 20;

    /// <summary>Most uploads one user can send in a minute. Defaults to 30.</summary>
    [Range(1, int.MaxValue)]
    public int UploadsPerMinute { get; set; } = 30;

    /// <inheritdoc />
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Store == AttachmentStoreKind.Disk && string.IsNullOrWhiteSpace(DiskRoot))
        {
            yield return new ValidationResult(
                "DiskRoot is required when Store is Disk.", [nameof(DiskRoot)]);
        }
    }
}
