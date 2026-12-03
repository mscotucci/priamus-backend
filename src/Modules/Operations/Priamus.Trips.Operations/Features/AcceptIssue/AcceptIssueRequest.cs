using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Validation;
using Priamus.Trips.Operations.Domain.Trips;
using Priamus.Trips.Operations.Resources;

namespace Priamus.Trips.Operations.Features.AcceptIssue;

/// <summary>
/// Request body for <c>POST /api/operations/backoffice/trips/{tripId}/issue-acceptance</c>.
/// </summary>
/// <param name="Reason">Why the missing documents are accepted: not empty nor spaces only, at most
/// <see cref="Trip.MaximumIssueReasonLength"/> characters.</param>
[ValidatableType]
public sealed record AcceptIssueRequest(
    [Required(ErrorMessageResourceType = typeof(OperationsMessages), ErrorMessageResourceName = nameof(OperationsMessages.Validation_Required))]
    [MaxLength(Trip.MaximumIssueReasonLength, ErrorMessageResourceType = typeof(OperationsMessages), ErrorMessageResourceName = nameof(OperationsMessages.Validation_MaxLength))]
    string Reason);
