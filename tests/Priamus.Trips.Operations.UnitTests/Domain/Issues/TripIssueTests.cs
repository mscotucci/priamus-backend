using Priamus.Trips.Operations.Domain.Attachments;
using Priamus.Trips.Operations.Domain.Issues;
using Priamus.Trips.Operations.Domain.Trips;
using Priamus.Trips.SharedKernel.Results;
using Priamus.Trips.SharedKernel.Security;
using Shouldly;
using Xunit;
using RegistryContracts = Priamus.Trips.Registry.Contracts;

namespace Priamus.Trips.Operations.UnitTests.Domain.Issues;

public sealed class TripIssueTests
{
    private static readonly Guid VehicleId = Guid.NewGuid();
    private static readonly DateOnly Today = new(2026, 11, 24);
    private static readonly DateTime AddedAt = new(2026, 11, 24, 8, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime EndedAt = new(2026, 11, 24, 17, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime AcceptedAt = new(2026, 11, 30, 10, 12, 0, DateTimeKind.Utc);
    private static readonly UserId User = new(Guid.NewGuid());

    private static readonly IReadOnlySet<TripDocument> None = new HashSet<TripDocument>();

    private static RegistryContracts.TripPricing Pricing() => new(
        RegistryContracts.TripRateSource.Contract,
        null,
        null,
        null,
        DayPrice: 50m,
        NightPrice: 60m,
        NightCallFee: 15m,
        RegistryContracts.TripMinimumKind.None,
        MinimumAmount: null,
        MinimumThreshold: null,
        MinimumOveragePrice: null,
        NightBandStart: new TimeOnly(22, 0),
        NightBandEnd: new TimeOnly(6, 0),
        NightSurcharge: true,
        IsNight: false,
        Quantity: 1,
        UnitPrice: 50m,
        BaseAmount: 50m,
        AmountAfterMinimum: 50m,
        MinimumApplied: false,
        AppliedNightCallFee: 0m,
        Total: 50m);

    private static Trip Planned() =>
        Trip.Add(TripId.New(), Guid.NewGuid(), Guid.NewGuid(), VehicleId, null, null, null, AddedAt, Today, User);

    private static Trip InProgress()
    {
        var trip = Planned();
        trip.StartAt(Today, new TimeOnly(8, 0)).IsSuccess.ShouldBeTrue();
        return trip;
    }

    private static Trip Ended(params string[] required)
    {
        var trip = InProgress();
        var priced = new RegistryContracts.PricedTrip(
            Guid.NewGuid(), RegistryContracts.TripMeasureKind.StartOnly, required, Pricing());
        trip.EndAt(new TimeOnly(10, 0), null, null, priced, number: 42, EndedAt).IsSuccess.ShouldBeTrue();
        return trip;
    }

    private static IReadOnlySet<TripDocument> Attached(params TripDocument[] documents) =>
        new HashSet<TripDocument>(documents);

    // ─── The rule ─────────────────────────────────────────────────────────

    [Fact]
    public void AnEndedTrip_MissesTheRequiredDocumentsWithNoAttachment_InTheOrderOfTheEnum()
    {
        var trip = Ended("WasteForm", "DeliveryNote", "DeliverySlip");

        TripIssue.MissingDocuments(trip, Attached(TripDocument.DeliverySlip))
            .ShouldBe([TripDocument.DeliveryNote, TripDocument.WasteForm]);
        TripIssue.IsOpen(trip, Attached(TripDocument.DeliverySlip)).ShouldBeTrue();
    }

    [Fact]
    public void AnEndedTrip_WithEveryRequiredDocumentAttached_MissesNothingAndIsNotOpen()
    {
        var trip = Ended("DeliveryNote", "WasteForm");

        TripIssue.MissingDocuments(trip, Attached(TripDocument.DeliveryNote, TripDocument.WasteForm)).ShouldBeEmpty();
        TripIssue.IsOpen(trip, Attached(TripDocument.DeliveryNote, TripDocument.WasteForm)).ShouldBeFalse();
    }

    [Fact]
    public void ADocumentAttachedThatIsNotRequired_DoesNotCoverARequiredOne()
    {
        var trip = Ended("DeliveryNote");

        TripIssue.MissingDocuments(trip, Attached(TripDocument.DeliverySlip)).ShouldBe([TripDocument.DeliveryNote]);
        TripIssue.IsOpen(trip, Attached(TripDocument.DeliverySlip)).ShouldBeTrue();
    }

    [Fact]
    public void TheDailySummaryAmongTheRequiredNames_IsNeverMissing()
    {
        var onlySummary = Ended("DailySummary");
        var summaryAndNote = Ended("DailySummary", "DeliveryNote");

        TripIssue.MissingDocuments(onlySummary, None).ShouldBeEmpty();
        TripIssue.IsOpen(onlySummary, None).ShouldBeFalse();
        TripIssue.MissingDocuments(summaryAndNote, None).ShouldBe([TripDocument.DeliveryNote]);
    }

    [Fact]
    public void AnEndedTripWithNothingRequired_IsNotOpen()
    {
        TripIssue.IsOpen(Ended(), None).ShouldBeFalse();
    }

    [Fact]
    public void AnEndedTrip_IsOpenAtOnce_WithNoToleranceOfTime()
    {
        // Ended a moment ago, on the same day: nothing waits.
        var trip = Ended("DeliveryNote");

        TripIssue.IsOpen(trip, None).ShouldBeTrue();
    }

    [Fact]
    public void APlannedTripAndATripInProgress_AreNeverOpen()
    {
        // The required names are only saved when a trip is ended, so a trip that is not ended has none:
        // the rule must still answer "not open" by the state alone.
        TripIssue.MissingDocuments(Planned(), None).ShouldBeEmpty();
        TripIssue.IsOpen(Planned(), None).ShouldBeFalse();
        TripIssue.MissingDocuments(InProgress(), None).ShouldBeEmpty();
        TripIssue.IsOpen(InProgress(), None).ShouldBeFalse();
    }

    [Fact]
    public void TheRuleFollowsTheAttachmentsInBothDirections()
    {
        var trip = Ended("DeliveryNote", "WasteForm");

        TripIssue.IsOpen(trip, Attached(TripDocument.DeliveryNote)).ShouldBeTrue();
        TripIssue.IsOpen(trip, Attached(TripDocument.DeliveryNote, TripDocument.WasteForm)).ShouldBeFalse();
        TripIssue.IsOpen(trip, Attached(TripDocument.DeliveryNote)).ShouldBeTrue();
    }

    [Fact]
    public void AnAcceptedTrip_IsNotOpenWhateverIsAttached()
    {
        var trip = Ended("DeliveryNote");
        trip.AcceptIssue("Lo manda per email", AcceptedAt, User, None).IsSuccess.ShouldBeTrue();

        TripIssue.IsOpen(trip, None).ShouldBeFalse();
    }

    // ─── The acceptance ───────────────────────────────────────────────────

    [Fact]
    public void AcceptIssue_KeepsWhoWhenAndTheTrimmedReason_AndNothingElseChanges()
    {
        var trip = Ended("DeliveryNote", "WasteForm");
        var version = trip.Version;
        var number = trip.Number;
        var endedAt = trip.EndedAt;
        var required = trip.RequiredDocuments.ToList();
        var total = trip.Pricing!.Total;

        var result = trip.AcceptIssue("  Il DDT arriva per email  ", AcceptedAt, User, None);

        result.IsSuccess.ShouldBeTrue();
        trip.IssueAcceptedAt.ShouldBe(AcceptedAt);
        trip.IssueAcceptedBy.ShouldBe(User);
        trip.IssueAcceptanceReason.ShouldBe("Il DDT arriva per email");
        trip.Version.ShouldBe(version + 1);
        trip.State.ShouldBe(TripState.Ended);
        trip.Number.ShouldBe(number);
        trip.EndedAt.ShouldBe(endedAt);
        trip.RequiredDocuments.ShouldBe(required);
        trip.Pricing!.Total.ShouldBe(total);
        TripIssue.IsOpen(trip, None).ShouldBeFalse();
    }

    [Fact]
    public void OneAcceptance_CoversEveryMissingDocument()
    {
        var trip = Ended("DeliveryNote", "DeliverySlip", "WasteForm");

        trip.AcceptIssue("Mai arrivati", AcceptedAt, User, None).IsSuccess.ShouldBeTrue();

        TripIssue.MissingDocuments(trip, None).Count.ShouldBe(3);
        TripIssue.IsOpen(trip, None).ShouldBeFalse();
    }

    [Fact]
    public void AnAcceptedTrip_RefusesASecondAcceptance_AndKeepsTheFirstReason()
    {
        var trip = Ended("DeliveryNote");
        trip.AcceptIssue("Primo motivo", AcceptedAt, User, None).IsSuccess.ShouldBeTrue();
        var version = trip.Version;
        var other = new UserId(Guid.NewGuid());

        var result = trip.AcceptIssue("Secondo motivo", AcceptedAt.AddDays(1), other, None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("Operations.Issue.AlreadyAccepted");
        result.Error.Type.ShouldBe(ErrorType.Domain);
        trip.IssueAcceptanceReason.ShouldBe("Primo motivo");
        trip.IssueAcceptedAt.ShouldBe(AcceptedAt);
        trip.IssueAcceptedBy.ShouldBe(User);
        trip.Version.ShouldBe(version);
    }

    [Fact]
    public void ATripThatMissesNothing_RefusesTheAcceptanceAndSavesNothing()
    {
        var trip = Ended("DeliveryNote");
        var version = trip.Version;

        var result = trip.AcceptIssue("Motivo", AcceptedAt, User, Attached(TripDocument.DeliveryNote));

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("Operations.Issue.NothingMissing");
        result.Error.Type.ShouldBe(ErrorType.Domain);
        trip.IssueAcceptedAt.ShouldBeNull();
        trip.IssueAcceptedBy.ShouldBeNull();
        trip.IssueAcceptanceReason.ShouldBeNull();
        trip.Version.ShouldBe(version);
    }

    [Fact]
    public void ATripThatIsNotEnded_HasNothingMissing()
    {
        var result = InProgress().AcceptIssue("Motivo", AcceptedAt, User, None);

        result.Error.Code.ShouldBe("Operations.Issue.NothingMissing");
    }

    [Fact]
    public void AnAcceptanceHolds_WhateverIsAttachedOrRemovedAfterwards()
    {
        var trip = Ended("DeliveryNote", "WasteForm");
        trip.AcceptIssue("Motivo", AcceptedAt, User, None).IsSuccess.ShouldBeTrue();

        // Every required document attached later: still accepted, and not open.
        TripIssue.IsOpen(trip, Attached(TripDocument.DeliveryNote, TripDocument.WasteForm)).ShouldBeFalse();
        trip.IssueAcceptedAt.ShouldBe(AcceptedAt);

        // One removed again: the trip does not become an issue again.
        TripIssue.IsOpen(trip, Attached(TripDocument.DeliveryNote)).ShouldBeFalse();
        trip.IssueAcceptanceReason.ShouldBe("Motivo");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void AReasonEmptyOnceTrimmed_IsAnArgumentTheHandlerMustNeverPass(string reason)
    {
        var trip = Ended("DeliveryNote");

        Should.Throw<ArgumentOutOfRangeException>(() => trip.AcceptIssue(reason, AcceptedAt, User, None));
        trip.IssueAcceptedAt.ShouldBeNull();
    }

    [Fact]
    public void AReasonOver200Characters_IsAnArgumentTheHandlerMustNeverPass()
    {
        var trip = Ended("DeliveryNote");

        Should.Throw<ArgumentOutOfRangeException>(
            () => trip.AcceptIssue(new string('a', 201), AcceptedAt, User, None));
        trip.AcceptIssue(new string('a', 200), AcceptedAt, User, None).IsSuccess.ShouldBeTrue();
        trip.IssueAcceptanceReason!.Length.ShouldBe(200);
    }
}
