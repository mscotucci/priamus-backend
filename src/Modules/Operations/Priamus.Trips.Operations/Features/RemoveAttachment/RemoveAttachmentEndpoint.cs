using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Priamus.Trips.Identity.Contracts;
using Priamus.Trips.SharedKernel.Http;

namespace Priamus.Trips.Operations.Features.RemoveAttachment;

/// <summary>
/// HTTP endpoint for <c>DELETE /api/operations/driver/trips/{tripId}/attachments/{attachmentId}</c>.
/// </summary>
public static class RemoveAttachmentEndpoint
{
    /// <summary>
    /// Maps the RemoveAttachment endpoint.
    /// </summary>
    public static IEndpointRouteBuilder MapRemoveAttachment(this IEndpointRouteBuilder app)
    {
        app.MapDelete("/api/operations/driver/trips/{tripId:guid}/attachments/{attachmentId:guid}", HandleAsync)
            .RequireAuthorization(AuthorizationPolicies.Driver)
            .WithName("RemoveAttachment")
            .WithTags("Operations.Driver")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        return app;
    }

    private static async Task<IResult> HandleAsync(
        [FromRoute] Guid tripId,
        [FromRoute] Guid attachmentId,
        [FromServices] RemoveAttachmentHandler handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(tripId, attachmentId, cancellationToken);

        return result.Match(
            onSuccess: () => Results.NoContent(),
            onFailure: error => error.ToProblemDetails());
    }
}
