using Priamus.Trips.Operations.Domain.Attachments;
using Shouldly;
using Xunit;

namespace Priamus.Trips.Operations.UnitTests.Domain.Attachments;

public sealed class TripDocumentLayoutTests
{
    [Fact]
    public void Order_PutsTheRequiredDocumentsFirstEachGroupInTheOrderOfTheEnum()
    {
        var order = TripDocumentLayout.Order(["WasteForm", "DeliverySlip"]);

        order.ShouldBe(
        [
            (TripDocument.DeliverySlip, true),
            (TripDocument.WasteForm, true),
            (TripDocument.DeliveryNote, false),
        ]);
    }

    [Fact]
    public void Order_WithNothingRequired_ListsTheThreeDocumentsNotRequired()
    {
        TripDocumentLayout.Order([]).ShouldBe(
        [
            (TripDocument.DeliveryNote, false),
            (TripDocument.DeliverySlip, false),
            (TripDocument.WasteForm, false),
        ]);
    }

    [Theory]
    [InlineData("DailySummary")]
    [InlineData("Unknown")]
    [InlineData("1")]
    [InlineData("deliverynote")]
    public void Required_ANameThatIsNotATripDocument_IsLeftOut(string name)
    {
        TripDocumentLayout.Required([name, "DeliveryNote"]).ShouldBe([TripDocument.DeliveryNote]);
    }

    [Fact]
    public void Required_TheDailySummaryRequiredAlongsideEveryDocument_ListsOnlyTheThreeInTheirOrder()
    {
        TripDocumentLayout.Required(["DailySummary", "WasteForm", "DeliveryNote", "DeliverySlip"])
            .ShouldBe([TripDocument.DeliveryNote, TripDocument.DeliverySlip, TripDocument.WasteForm]);
    }
}
