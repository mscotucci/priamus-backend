using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Priamus.Trips.Identity.Contracts;
using Priamus.Trips.Operations.Features.ListStatements;
using Priamus.Trips.SharedKernel.Http;

namespace Priamus.Trips.Operations.Features.GetStatementPdf;

/// <summary>
/// HTTP endpoint for <c>GET /api/operations/backoffice/statements/{customerId}/pdf</c>.
/// </summary>
public static class GetStatementPdfEndpoint
{
    private const string ContentType = "application/pdf";

    /// <summary>
    /// Maps the GetStatementPdf endpoint.
    /// </summary>
    public static IEndpointRouteBuilder MapGetStatementPdf(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/operations/backoffice/statements/{customerId:guid}/pdf", HandleAsync)
            .RequireAuthorization(AuthorizationPolicies.BackOfficeOrAdmin)
            .WithName("GetStatementPdf")
            .WithTags("Operations.BackOffice")
            .Produces(StatusCodes.Status200OK, contentType: ContentType)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        return app;
    }

    private static async Task<IResult> HandleAsync(
        [FromRoute] Guid customerId,
        [AsParameters] ListStatementsRequest request,
        [FromServices] GetStatementPdfHandler handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(customerId, request, cancellationToken);

        return result.Match(
            onSuccess: file => Results.File(file.Content, ContentType, file.FileName),
            onFailure: error => error.ToProblemDetails());
    }
}
