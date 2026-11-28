using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Priamus.Trips.Identity.Contracts;
using Priamus.Trips.SharedKernel.Http;

namespace Priamus.Trips.Operations.Features.GetAttachmentFile;

/// <summary>
/// HTTP endpoint for <c>GET /api/operations/backoffice/trips/{tripId}/attachments/{attachmentId}/file</c>.
/// </summary>
public static class GetAttachmentFileEndpoint
{
    /// <summary>
    /// Maps the GetAttachmentFile endpoint.
    /// </summary>
    public static IEndpointRouteBuilder MapGetAttachmentFile(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/operations/backoffice/trips/{tripId:guid}/attachments/{attachmentId:guid}/file", HandleAsync)
            .RequireAuthorization(AuthorizationPolicies.BackOfficeOrAdmin)
            .WithName("GetAttachmentFile")
            .WithTags("Operations.BackOffice")
            .Produces(StatusCodes.Status200OK, contentType: "image/jpeg", additionalContentTypes: "application/pdf")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        return app;
    }

    private static async Task<IResult> HandleAsync(
        [FromRoute] Guid tripId,
        [FromRoute] Guid attachmentId,
        [FromServices] GetAttachmentFileHandler handler,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(tripId, attachmentId, cancellationToken);

        return result.Match(
            onSuccess: file =>
            {
                context.Response.Headers.XContentTypeOptions = "nosniff";
                context.Response.Headers.ContentSecurityPolicy = "sandbox";
                return Results.Stream(file.Content, file.ContentType);
            },
            onFailure: error => error.ToProblemDetails());
    }
}
