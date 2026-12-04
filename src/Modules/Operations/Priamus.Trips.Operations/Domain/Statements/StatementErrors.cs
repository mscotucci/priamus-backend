using Priamus.Trips.SharedKernel.Results;

namespace Priamus.Trips.Operations.Domain.Statements;

/// <summary>Errors of the statements of a customer.</summary>
/// <remarks>Codes follow the <c>Operations.Statement.{ErrorName}</c> PascalCase convention.</remarks>
public static class StatementErrors
{
    /// <summary>The customer is unknown or has no ended trip in the period.</summary>
    public static readonly Error NotFound = Error.NotFound(
        "Operations.Statement.NotFound",
        "The customer has no ended trip in the period.");
}
