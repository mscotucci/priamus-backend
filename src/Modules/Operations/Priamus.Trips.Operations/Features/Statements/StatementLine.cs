using Priamus.Trips.Operations.Features.ListTripCustomers;
using Priamus.Trips.Operations.Features.ListTripLocations;
using Priamus.Trips.Registry.Contracts;
using TripMeasureKind = Priamus.Trips.Operations.Domain.Trips.TripMeasureKind;
using TripMinimumKind = Priamus.Trips.Operations.Domain.Trips.TripMinimumKind;

namespace Priamus.Trips.Operations.Features.Statements;

/// <summary>One ended trip of a statement, with the names of what it refers to and what it was priced with.</summary>
/// <param name="Number">The trip number.</param>
/// <param name="Day">The trip day.</param>
/// <param name="Customer">The customer.</param>
/// <param name="Pickup">The pickup location; <c>null</c> when none was named.</param>
/// <param name="Delivery">The delivery location; <c>null</c> when none was named.</param>
/// <param name="Driver">The driver.</param>
/// <param name="Vehicle">The tractor or standalone vehicle.</param>
/// <param name="Trailer">The trailer; <c>null</c> when none.</param>
/// <param name="Measure">The pricing mode of the trip.</param>
/// <param name="Quantity">Minutes, kilograms or kilometres; <c>null</c> for a trip priced by trip.</param>
/// <param name="UnitPrice">The price used: day or night.</param>
/// <param name="IsNight">Whether the trip was priced at the night price.</param>
/// <param name="NightCallFee">The night call fee added; <c>null</c> when none.</param>
/// <param name="MinimumApplied">Whether the contract's minimum rule changed the amount.</param>
/// <param name="MinimumKind">The kind of minimum rule of the rate used.</param>
/// <param name="MinimumAmount">The amount of the minimum rule; <c>null</c> when none.</param>
/// <param name="MinimumThreshold">The threshold of a tiered overage (hours, tons or kilometres); <c>null</c> otherwise.</param>
/// <param name="Total">The amount of the trip.</param>
/// <param name="IsOpenIssue">Whether the trip is an open issue.</param>
internal sealed record StatementLine(
    long? Number,
    DateOnly Day,
    TripCustomerDto Customer,
    TripLocationDto? Pickup,
    TripLocationDto? Delivery,
    TripDriverName Driver,
    TripVehicle Vehicle,
    TripVehicle? Trailer,
    TripMeasureKind Measure,
    int? Quantity,
    decimal UnitPrice,
    bool IsNight,
    decimal? NightCallFee,
    bool MinimumApplied,
    TripMinimumKind MinimumKind,
    decimal? MinimumAmount,
    decimal? MinimumThreshold,
    decimal Total,
    bool IsOpenIssue);
