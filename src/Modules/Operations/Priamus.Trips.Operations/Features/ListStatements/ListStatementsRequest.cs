using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Validation;
using Priamus.Trips.Operations.Resources;

namespace Priamus.Trips.Operations.Features.ListStatements;

/// <summary>
/// Query-string parameters for <c>GET /api/operations/backoffice/statements</c>: the period of the ended
/// trips to sum, by trip day.
/// </summary>
/// <remarks>
/// Mutable class (not record) required by ASP.NET Core query-string model binding.
/// </remarks>
[ValidatableType]
public sealed class ListStatementsRequest : IValidatableObject
{
    /// <summary>First trip day of the period, included.</summary>
    [Required(ErrorMessageResourceType = typeof(OperationsMessages), ErrorMessageResourceName = nameof(OperationsMessages.Validation_Required))]
    public DateOnly? From { get; set; }

    /// <summary>Last trip day of the period, included.</summary>
    [Required(ErrorMessageResourceType = typeof(OperationsMessages), ErrorMessageResourceName = nameof(OperationsMessages.Validation_Required))]
    public DateOnly? To { get; set; }

    /// <inheritdoc />
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (From > To)
        {
            yield return new ValidationResult(OperationsMessages.Validation_PeriodOrder, [nameof(From), nameof(To)]);
        }
    }
}
