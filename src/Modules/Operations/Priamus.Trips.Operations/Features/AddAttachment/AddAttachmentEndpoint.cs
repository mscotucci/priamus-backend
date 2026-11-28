using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using Priamus.Trips.Identity.Contracts;
using Priamus.Trips.Operations.Application.Abstractions;
using Priamus.Trips.Operations.Domain.Attachments;
using Priamus.Trips.SharedKernel.Http;

namespace Priamus.Trips.Operations.Features.AddAttachment;

/// <summary>
/// HTTP endpoint for <c>PUT /api/operations/driver/trips/{tripId}/attachments/{attachmentId}?document=</c>.
/// The body is the file itself, not a multipart form.
/// </summary>
public static class AddAttachmentEndpoint
{
    /// <summary>
    /// Maps the AddAttachment endpoint.
    /// </summary>
    public static IEndpointRouteBuilder MapAddAttachment(this IEndpointRouteBuilder app)
    {
        app.MapPut("/api/operations/driver/trips/{tripId:guid}/attachments/{attachmentId:guid}", HandleAsync)
            .RequireAuthorization(AuthorizationPolicies.Driver)
            .RequireRateLimiting(AttachmentRateLimit.PolicyName)
            .WithName("AddAttachment")
            .WithTags("Operations.Driver")
            .Produces<TripAttachmentDto>(StatusCodes.Status200OK)
            .Produces<TripAttachmentDto>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .Produces(StatusCodes.Status429TooManyRequests);

        return app;
    }

    private static async Task<IResult> HandleAsync(
        [FromRoute] Guid tripId,
        [FromRoute] Guid attachmentId,
        [FromQuery] TripDocument document,
        HttpContext context,
        [FromServices] IOptions<AttachmentsOptions> options,
        [FromServices] AddAttachmentHandler handler,
        CancellationToken cancellationToken)
    {
        // A body longer than the limit is cut by the server before it is read whole, when the server enforces one.
        var bodyLimit = context.Features.Get<IHttpMaxRequestBodySizeFeature>();
        if (bodyLimit is { IsReadOnly: false })
        {
            bodyLimit.MaxRequestBodySize = options.Value.MaxFileBytes;
        }

        var result = await handler.HandleAsync(
            tripId,
            attachmentId,
            document,
            context.Request.Body,
            context.Request.ContentLength,
            cancellationToken);

        return result.Match(
            onSuccess: outcome => outcome.Created
                ? Results.Json(outcome.Attachment, statusCode: StatusCodes.Status201Created)
                : Results.Ok(outcome.Attachment),
            onFailure: error => error.ToProblemDetails());
    }
}
