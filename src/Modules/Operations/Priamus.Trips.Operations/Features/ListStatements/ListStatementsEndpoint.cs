using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Priamus.Trips.Identity.Contracts;
using Priamus.Trips.SharedKernel.Http;

namespace Priamus.Trips.Operations.Features.ListStatements;

/// <summary>
/// HTTP endpoint for <c>GET /api/operations/backoffice/statements</c>.
/// </summary>
public static class ListStatementsEndpoint
{
    /// <summary>
    /// Maps the ListStatements endpoint.
    /// </summary>
    public static IEndpointRouteBuilder MapListStatements(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/operations/backoffice/statements", HandleAsync)
            .RequireAuthorization(AuthorizationPolicies.BackOfficeOrAdmin)
            .WithName("ListStatements")
            .WithTags("Operations.BackOffice")
            .Produces<StatementsResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        return app;
    }

    private static async Task<IResult> HandleAsync(
        [AsParameters] ListStatementsRequest request,
        [FromServices] ListStatementsHandler handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(request, cancellationToken);

        return result.Match(
            onSuccess: response => Results.Ok(response),
            onFailure: error => error.ToProblemDetails());
    }
}
