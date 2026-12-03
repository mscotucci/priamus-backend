using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Priamus.Trips.Identity.Contracts;
using Priamus.Trips.SharedKernel.Http;

namespace Priamus.Trips.Operations.Features.AcceptIssue;

/// <summary>
/// HTTP endpoint for <c>POST /api/operations/backoffice/trips/{tripId}/issue-acceptance</c>.
/// </summary>
public static class AcceptIssueEndpoint
{
    /// <summary>
    /// Maps the AcceptIssue endpoint.
    /// </summary>
    public static IEndpointRouteBuilder MapAcceptIssue(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/operations/backoffice/trips/{tripId:guid}/issue-acceptance", HandleAsync)
            .RequireAuthorization(AuthorizationPolicies.BackOfficeOrAdmin)
            .WithName("AcceptIssue")
            .WithTags("Operations.BackOffice")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        return app;
    }

    private static async Task<IResult> HandleAsync(
        [FromRoute] Guid tripId,
        [FromBody] AcceptIssueRequest request,
        [FromServices] AcceptIssueHandler handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(tripId, request, cancellationToken);

        return result.Match(
            onSuccess: () => Results.NoContent(),
            onFailure: error => error.ToProblemDetails());
    }
}
