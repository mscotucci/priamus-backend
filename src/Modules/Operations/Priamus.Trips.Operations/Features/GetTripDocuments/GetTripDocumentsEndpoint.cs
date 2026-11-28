using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Priamus.Trips.Identity.Contracts;
using Priamus.Trips.SharedKernel.Http;

namespace Priamus.Trips.Operations.Features.GetTripDocuments;

/// <summary>
/// HTTP endpoint for <c>GET /api/operations/driver/trips/{tripId}/documents</c>.
/// </summary>
public static class GetTripDocumentsEndpoint
{
    /// <summary>
    /// Maps the GetTripDocuments endpoint.
    /// </summary>
    public static IEndpointRouteBuilder MapGetTripDocuments(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/operations/driver/trips/{tripId:guid}/documents", HandleAsync)
            .RequireAuthorization(AuthorizationPolicies.Driver)
            .WithName("GetTripDocuments")
            .WithTags("Operations.Driver")
            .Produces<TripDocumentsResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        return app;
    }

    private static async Task<IResult> HandleAsync(
        [FromRoute] Guid tripId,
        [FromServices] GetTripDocumentsHandler handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(tripId, cancellationToken);

        return result.Match(
            onSuccess: response => Results.Ok(response),
            onFailure: error => error.ToProblemDetails());
    }
}
