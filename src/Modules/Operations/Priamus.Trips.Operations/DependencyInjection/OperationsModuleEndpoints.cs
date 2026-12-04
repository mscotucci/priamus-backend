using Microsoft.AspNetCore.Routing;
using Priamus.Trips.Operations.Features.AcceptIssue;
using Priamus.Trips.Operations.Features.AddAttachment;
using Priamus.Trips.Operations.Features.AddTrip;
using Priamus.Trips.Operations.Features.CheckTripAnswers;
using Priamus.Trips.Operations.Features.DeleteTrip;
using Priamus.Trips.Operations.Features.EndTrip;
using Priamus.Trips.Operations.Features.ExportStatementsExcel;
using Priamus.Trips.Operations.Features.GetAttachmentFile;
using Priamus.Trips.Operations.Features.GetBackOfficeTrip;
using Priamus.Trips.Operations.Features.GetDriverHome;
using Priamus.Trips.Operations.Features.GetNewTrip;
using Priamus.Trips.Operations.Features.GetStatementPdf;
using Priamus.Trips.Operations.Features.GetTrip;
using Priamus.Trips.Operations.Features.GetTripDocuments;
using Priamus.Trips.Operations.Features.GetTripQuestions;
using Priamus.Trips.Operations.Features.ListBackOfficeTrips;
using Priamus.Trips.Operations.Features.ListMyTrips;
using Priamus.Trips.Operations.Features.ListStatements;
using Priamus.Trips.Operations.Features.ListTripCustomers;
using Priamus.Trips.Operations.Features.ListTripLocations;
using Priamus.Trips.Operations.Features.ListTripVehicles;
using Priamus.Trips.Operations.Features.RemoveAttachment;
using Priamus.Trips.Operations.Features.StartTrip;

namespace Priamus.Trips.Operations.DependencyInjection;

/// <summary>
/// Enumerates all Operations module HTTP endpoints.
/// </summary>
public static class OperationsModuleEndpoints
{
    /// <summary>
    /// Maps all Operations module endpoints onto the given route builder.
    /// </summary>
    public static IEndpointRouteBuilder MapOperationsEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapListTripLocations();
        app.MapListTripVehicles();
        app.MapListTripCustomers();
        app.MapGetTripQuestions();
        app.MapGetDriverHome();
        app.MapGetNewTrip();
        app.MapGetTrip();
        app.MapGetTripDocuments();
        app.MapCheckTripAnswers();
        app.MapAddTrip();
        app.MapStartTrip();
        app.MapEndTrip();
        app.MapDeleteTrip();
        app.MapListBackOfficeTrips();
        app.MapListStatements();
        app.MapExportStatementsExcel();
        app.MapGetStatementPdf();
        app.MapGetBackOfficeTrip();
        app.MapGetAttachmentFile();
        app.MapListMyTrips();
        app.MapAddAttachment();
        app.MapRemoveAttachment();
        app.MapAcceptIssue();
        return app;
    }
}
