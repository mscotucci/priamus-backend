using Priamus.Trips.Operations.Domain.Attachments;
using Priamus.Trips.Operations.Domain.Trips;
using Shouldly;
using Xunit;

namespace Priamus.Trips.Operations.UnitTests.Domain.Attachments;

public sealed class AttachmentKeyTests
{
    [Fact]
    public void For_BuildsTheKeyFromTheTripAndTheAttachment()
    {
        var tripId = new TripId(Guid.Parse("11111111-2222-3333-4444-555555555555"));
        var attachmentId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");

        AttachmentKey.For(tripId, attachmentId)
            .ShouldBe("trips/11111111222233334444555555555555/aaaaaaaabbbbccccddddeeeeeeeeeeee");
    }

    [Fact]
    public void IsValid_AKeyMadeByFor_IsValid()
    {
        AttachmentKey.IsValid(AttachmentKey.For(TripId.New(), Guid.NewGuid())).ShouldBeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("../secret")]
    [InlineData("trips/../../etc/passwd")]
    [InlineData("/trips/11111111222233334444555555555555/aaaaaaaabbbbccccddddeeeeeeeeeeee")]
    [InlineData(@"C:\trips\11111111222233334444555555555555\aaaaaaaabbbbccccddddeeeeeeeeeeee")]
    [InlineData("other/11111111222233334444555555555555/aaaaaaaabbbbccccddddeeeeeeeeeeee")]
    [InlineData("trips/11111111222233334444555555555555/aaaaaaaabbbbccccddddeeeeeeeeeeee/extra")]
    [InlineData("trips/11111111222233334444555555555555/aaaaaaaabbbbccccddddeeeeeeeeeeee\n")]
    [InlineData("trips/11111111-2222-3333-4444-555555555555/aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee")]
    [InlineData("trips/11111111222233334444555555555555/AAAAAAAABBBBCCCCDDDDEEEEEEEEEEEE")]
    [InlineData("trips/1111/aaaa")]
    public void IsValid_AnythingElse_IsRefused(string? key)
    {
        AttachmentKey.IsValid(key).ShouldBeFalse();
    }
}
