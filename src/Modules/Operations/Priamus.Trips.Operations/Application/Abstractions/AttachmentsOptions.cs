using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;

namespace Priamus.Trips.Operations.Application.Abstractions;

/// <summary>Which implementation of <see cref="IAttachmentStore"/> keeps the files.</summary>
public enum AttachmentStoreKind
{
    /// <summary>A folder on the local disk.</summary>
    Disk,

    /// <summary>A bucket of an S3-compatible service.</summary>
    S3,
}

/// <summary>Where the <see cref="AttachmentStoreKind.S3"/> store finds its bucket and how it signs requests.</summary>
public sealed class S3AttachmentStoreOptions
{
    /// <summary>Address of the service, without the bucket (path-style addressing).</summary>
    public string Endpoint { get; set; } = string.Empty;

    /// <summary>Region the requests are signed for.</summary>
    public string Region { get; set; } = string.Empty;

    /// <summary>The bucket that holds the files; it must already exist.</summary>
    public string Bucket { get; set; } = string.Empty;

    /// <summary>Access key id.</summary>
    public string AccessKey { get; set; } = string.Empty;

    /// <summary>Secret access key.</summary>
    public string SecretKey { get; set; } = string.Empty;
}

/// <summary>
/// Configuration of trip attachments. Bound from the "Operations:Attachments" section and validated on start.
/// </summary>
public sealed partial class AttachmentsOptions : IValidatableObject
{
    /// <summary>The store that keeps the files.</summary>
    public AttachmentStoreKind Store { get; set; } = AttachmentStoreKind.Disk;

    /// <summary>The folder of the <see cref="AttachmentStoreKind.Disk"/> store; required for it.</summary>
    public string DiskRoot { get; set; } = string.Empty;

    /// <summary>Settings of the <see cref="AttachmentStoreKind.S3"/> store; every value is required for it.</summary>
    public S3AttachmentStoreOptions S3 { get; set; } = new();

    /// <summary>
    /// How old a file with no attachment row must be before the sweep deletes it. Defaults to one day, far
    /// longer than a request takes to save its row.
    /// </summary>
    [Range(typeof(TimeSpan), "00:01:00", "365.00:00:00")]
    public TimeSpan OrphanGracePeriod { get; set; } = TimeSpan.FromDays(1);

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

        if (Store != AttachmentStoreKind.S3)
        {
            yield break;
        }

        if (!Uri.TryCreate(S3.Endpoint, UriKind.Absolute, out var endpoint)
            || (endpoint.Scheme != Uri.UriSchemeHttps && endpoint.Scheme != Uri.UriSchemeHttp)
            || endpoint.Query.Length > 0)
        {
            yield return new ValidationResult(
                "S3:Endpoint must be an http or https address without a query when Store is S3.", [nameof(S3)]);
        }

        if (!BucketName().IsMatch(S3.Bucket))
        {
            yield return new ValidationResult(
                "S3:Bucket must be 3 to 63 lowercase letters, digits, dots or hyphens when Store is S3.", [nameof(S3)]);
        }

        if (string.IsNullOrWhiteSpace(S3.Region)
            || string.IsNullOrWhiteSpace(S3.AccessKey)
            || string.IsNullOrWhiteSpace(S3.SecretKey))
        {
            yield return new ValidationResult(
                "S3:Region, S3:AccessKey and S3:SecretKey are required when Store is S3.", [nameof(S3)]);
        }
    }

    [GeneratedRegex(@"^[a-z0-9][a-z0-9.-]{1,61}[a-z0-9]\z", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex BucketName();
}
