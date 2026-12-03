using Priamus.Trips.SharedKernel.Results;

namespace Priamus.Trips.Operations.Domain.Issues;

/// <summary>Errors of the acceptance of the documents a trip misses.</summary>
/// <remarks>Codes follow the <c>Operations.Issue.{ErrorName}</c> PascalCase convention.</remarks>
public static class IssueErrors
{
    /// <summary>The missing documents of the trip were already accepted.</summary>
    public static readonly Error AlreadyAccepted = Error.Domain(
        "Operations.Issue.AlreadyAccepted",
        "The missing documents were already accepted.");

    /// <summary>The trip has no required document missing: there is nothing to accept.</summary>
    public static readonly Error NothingMissing = Error.Domain(
        "Operations.Issue.NothingMissing",
        "The trip has no missing documents.");
}
