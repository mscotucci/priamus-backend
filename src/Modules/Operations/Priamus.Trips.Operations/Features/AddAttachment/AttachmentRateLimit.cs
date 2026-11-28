namespace Priamus.Trips.Operations.Features.AddAttachment;

/// <summary>The name of the rate-limiter policy of the add endpoint.</summary>
public static class AttachmentRateLimit
{
    /// <summary>A fixed window per signed-in user, sized by <c>UploadsPerMinute</c>.</summary>
    public const string PolicyName = "operations-attachment-uploads";
}
