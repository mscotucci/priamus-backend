using Priamus.Trips.Operations.Domain.Attachments;
using Priamus.Trips.Operations.Domain.Trips;
using Priamus.Trips.SharedKernel.Security;
using Shouldly;
using Xunit;
using RegistryContracts = Priamus.Trips.Registry.Contracts;

namespace Priamus.Trips.Operations.UnitTests.Domain.Attachments;

public sealed class TripAttachmentTests
{
    private static readonly Guid DriverId = Guid.NewGuid();
    private static readonly DateOnly Today = new(2026, 11, 28);
    private static readonly DateTime AddedAt = new(2026, 11, 28, 8, 0, 0, DateTimeKind.Utc);
    private static readonly UserId User = new(Guid.NewGuid());

    private static Trip Planned() =>
        Trip.Add(TripId.New(), DriverId, Guid.NewGuid(), Guid.NewGuid(), null, null, null, AddedAt, Today, User);

    private static Trip InProgress(DateOnly day)
    {
        var trip = Planned();
        trip.StartAt(day, new TimeOnly(8, 0)).IsSuccess.ShouldBeTrue();
        return trip;
    }

    private static Trip EndedOn(DateOnly day)
    {
        var trip = InProgress(day);
        var priced = new RegistryContracts.PricedTrip(
            Guid.NewGuid(),
            RegistryContracts.TripMeasureKind.StartAndEnd,
            ["DeliveryNote"],
            new RegistryContracts.TripPricing(
                RegistryContracts.TripRateSource.Contract, null, null, null,
                DayPrice: 50m, NightPrice: 60m, NightCallFee: 15m,
                RegistryContracts.TripMinimumKind.None, null, null, null,
                new TimeOnly(22, 0), new TimeOnly(6, 0),
                NightSurcharge: false, IsNight: false, Quantity: 120, UnitPrice: 50m,
                BaseAmount: 100m, AmountAfterMinimum: 100m, MinimumApplied: false,
                AppliedNightCallFee: null, Total: 100m));
        trip.EndAt(new TimeOnly(10, 0), null, null, priced, number: 1, AddedAt).IsSuccess.ShouldBeTrue();
        return trip;
    }

    private static TripAttachment NewAttachment() => TripAttachment.Add(
        new TripAttachmentId(Guid.NewGuid()),
        TripId.New(),
        TripDocument.DeliveryNote,
        AttachmentFileKind.Jpeg,
        1234,
        AddedAt,
        User);

    private static readonly IReadOnlySet<TripDocument> NothingAttached = new HashSet<TripDocument>();
    private static readonly IReadOnlySet<TripDocument> DeliveryNoteAttached = new HashSet<TripDocument> { TripDocument.DeliveryNote };

    [Fact]
    public void WindowAllows_ATripInProgress_IsTrue()
    {
        TripAttachment.WindowAllows(InProgress(Today), Today, NothingAttached).ShouldBeTrue();
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(6, true)]
    [InlineData(7, false)]
    [InlineData(30, false)]
    public void WindowAllows_AnEndedTripWithItsDocumentsAttached_IsTrueUpToSixDaysAfterItsDay(int daysAgo, bool expected)
    {
        var trip = EndedOn(Today.AddDays(-daysAgo));

        TripAttachment.WindowAllows(trip, Today, DeliveryNoteAttached).ShouldBe(expected);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(7)]
    [InlineData(30)]
    public void WindowAllows_AnEndedTripMissingARequiredDocument_IsTrueWhateverItsDay(int daysAgo)
    {
        var trip = EndedOn(Today.AddDays(-daysAgo));

        TripAttachment.WindowAllows(trip, Today, NothingAttached).ShouldBeTrue();
    }

    [Theory]
    [InlineData(3, true)]
    [InlineData(30, false)]
    public void WindowAllows_AnEndedTripWhoseMissingDocumentsWereAccepted_IsTrueOnlyWithinTheSevenDays(
        int daysAgo, bool expected)
    {
        var trip = EndedOn(Today.AddDays(-daysAgo));
        trip.AcceptIssue("Not coming.", AddedAt, User, NothingAttached).IsSuccess.ShouldBeTrue();

        TripAttachment.WindowAllows(trip, Today, NothingAttached).ShouldBe(expected);
    }

    [Fact]
    public void WindowAllows_APlannedTrip_IsFalse()
    {
        TripAttachment.WindowAllows(Planned(), Today, NothingAttached).ShouldBeFalse();
    }

    [Fact]
    public void WindowAllows_ADeletedTripInProgress_IsFalse()
    {
        var trip = InProgress(Today);
        trip.Delete(AddedAt, User).IsSuccess.ShouldBeTrue();

        TripAttachment.WindowAllows(trip, Today, NothingAttached).ShouldBeFalse();
    }

    [Fact]
    public void Add_KeepsTheTripDocumentFileAndWhoAndWhen()
    {
        var id = new TripAttachmentId(Guid.NewGuid());
        var tripId = TripId.New();

        var attachment = TripAttachment.Add(
            id, tripId, TripDocument.WasteForm, AttachmentFileKind.Pdf, 4096, AddedAt, User);

        attachment.Id.ShouldBe(id);
        attachment.TripId.ShouldBe(tripId);
        attachment.Document.ShouldBe(TripDocument.WasteForm);
        attachment.FileKind.ShouldBe(AttachmentFileKind.Pdf);
        attachment.SizeBytes.ShouldBe(4096);
        attachment.AddedAt.ShouldBe(AddedAt);
        attachment.AddedBy.ShouldBe(User);
        attachment.RemovedAt.ShouldBeNull();
        attachment.RemovedBy.ShouldBeNull();
    }

    [Fact]
    public void Remove_MarksWhoAndWhen_AndAskedAgainKeepsTheFirstRemoval()
    {
        var attachment = NewAttachment();
        var firstAt = AddedAt.AddHours(1);
        var firstBy = new UserId(Guid.NewGuid());

        attachment.Remove(firstAt, firstBy);
        attachment.Remove(firstAt.AddHours(2), new UserId(Guid.NewGuid()));

        attachment.RemovedAt.ShouldBe(firstAt);
        attachment.RemovedBy.ShouldBe(firstBy);
        attachment.Version.ShouldBe(1);
    }

    [Fact]
    public void Key_OfTheTypedId_IsTheOneOfTheGuid()
    {
        var tripId = TripId.New();
        var attachmentId = Guid.NewGuid();

        AttachmentKey.For(tripId, new TripAttachmentId(attachmentId)).ShouldBe(AttachmentKey.For(tripId, attachmentId));
    }
}
