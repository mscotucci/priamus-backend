using Priamus.Trips.Operations.Features.ListTripCustomers;

namespace Priamus.Trips.Operations.Features.ListStatements;

/// <summary>The ended trips of a period summed per customer, with the figures and totals of the whole period.</summary>
/// <param name="Figures">Trips, customers and amount of the period; <c>null</c> when it has no ended trip.</param>
/// <param name="Rows">One row per customer with an ended trip in the period, highest amount first.</param>
/// <param name="Totals">The sums of every column of the rows; <c>null</c> when it has no ended trip.</param>
/// <param name="OpenIssues">How many trips of the period are open issues.</param>
public sealed record StatementsResponse(
    StatementFigures? Figures,
    IReadOnlyList<StatementRowDto> Rows,
    StatementRowDto? Totals,
    int OpenIssues);

/// <summary>What the page shows above the table, over the whole period.</summary>
/// <param name="Trips">How many ended trips the period has.</param>
/// <param name="Customers">How many distinct customers they are done for.</param>
/// <param name="Amount">The sum of their totals.</param>
public sealed record StatementFigures(int Trips, int Customers, decimal Amount);

/// <summary>
/// What one customer's ended trips of the period add up to; the same shape holds the totals of all rows, with
/// no customer.
/// </summary>
/// <param name="Customer">The customer; <c>null</c> in the totals.</param>
/// <param name="Trips">How many ended trips.</param>
/// <param name="ByHour">The amount of the trips priced by hour; <c>null</c> when there is none.</param>
/// <param name="ByWeight">The amount of the trips priced by weight; <c>null</c> when there is none.</param>
/// <param name="ByDistance">The amount of the trips priced by kilometres; <c>null</c> when there is none.</param>
/// <param name="ByTrip">The amount of the trips priced by trip; <c>null</c> when there is none.</param>
/// <param name="NightTrips">How many trips were priced at the night price.</param>
/// <param name="NightAmount">The sum of the totals of those trips, night call fee included.</param>
/// <param name="Amount">The sum of the totals of all the trips.</param>
/// <param name="OpenIssues">How many of the trips are open issues.</param>
public sealed record StatementRowDto(
    TripCustomerDto? Customer,
    int Trips,
    decimal? ByHour,
    decimal? ByWeight,
    decimal? ByDistance,
    decimal? ByTrip,
    int NightTrips,
    decimal NightAmount,
    decimal Amount,
    int OpenIssues);
