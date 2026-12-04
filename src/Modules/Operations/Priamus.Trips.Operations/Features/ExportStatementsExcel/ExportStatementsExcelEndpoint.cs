using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Priamus.Trips.Identity.Contracts;
using Priamus.Trips.Operations.Features.ListStatements;
using Priamus.Trips.SharedKernel.Http;

namespace Priamus.Trips.Operations.Features.ExportStatementsExcel;

/// <summary>
/// HTTP endpoint for <c>GET /api/operations/backoffice/statements/excel</c>.
/// </summary>
public static class ExportStatementsExcelEndpoint
{
    private const string ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    /// <summary>
    /// Maps the ExportStatementsExcel endpoint.
    /// </summary>
    public static IEndpointRouteBuilder MapExportStatementsExcel(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/operations/backoffice/statements/excel", HandleAsync)
            .RequireAuthorization(AuthorizationPolicies.BackOfficeOrAdmin)
            .WithName("ExportStatementsExcel")
            .WithTags("Operations.BackOffice")
            .Produces(StatusCodes.Status200OK, contentType: ContentType)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        return app;
    }

    private static async Task<IResult> HandleAsync(
        [AsParameters] ListStatementsRequest request,
        [FromServices] ExportStatementsExcelHandler handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(request, cancellationToken);

        return result.Match(
            onSuccess: file => Results.File(file.Content, ContentType, file.FileName),
            onFailure: error => error.ToProblemDetails());
    }
}
