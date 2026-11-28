using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Priamus.Trips.IntegrationTesting;
using Priamus.Trips.Operations.Application.Abstractions;
using Priamus.Trips.Operations.Domain.Attachments;
using Priamus.Trips.Operations.Domain.Trips;
using Priamus.Trips.Operations.IntegrationTests.Infrastructure;
using Shouldly;
using Xunit;

namespace Priamus.Trips.Operations.IntegrationTests.Features.GetAttachmentFile;

/// <summary>
/// Endpoint integration tests for
/// <c>GET /api/operations/backoffice/trips/{tripId}/attachments/{attachmentId}/file</c>, with a clock fixed at
/// 12:00 in Italy on 2026-06-15 and the test authentication scheme. The rows and the stored files are written
/// directly.
/// </summary>
public sealed class GetAttachmentFileEndpointTests : AttachmentEndpointTestBase
{
    public GetAttachmentFileEndpointTests(PostgresFixture fixture) : base(fixture)
    {
    }

    private static string FileUrl(Guid tripId, Guid attachmentId) =>
        $"/api/operations/backoffice/trips/{tripId}/attachments/{attachmentId}/file";

    private static HttpClient BackOffice(WebApplicationFactory<Program> factory) =>
        TestCaller.WithRole("BackOffice").ApplyTo(factory.CreateClient());

    private async Task<Guid> AttachAsync(
        WebApplicationFactory<Program> factory,
        TripId tripId,
        AttachmentFileKind kind,
        byte[]? content,
        bool removed = false)
    {
        var id = Guid.NewGuid();
        await using (var db = NewContext())
        {
            var attachment = TripAttachment.Add(
                new TripAttachmentId(id), tripId, TripDocument.DeliveryNote, kind, 64, NowUtc, FakeCurrentUser.ActorId);
            if (removed)
            {
                attachment.Remove(NowUtc, FakeCurrentUser.ActorId);
            }

            db.TripAttachments.Add(attachment);
            await db.SaveChangesAsync(Ct);
        }

        if (content is not null)
        {
            await factory.Services.GetRequiredService<IAttachmentStore>()
                .PutAsync(AttachmentKey.For(tripId, id), new MemoryStream(content), Ct);
        }

        return id;
    }

    private async Task DeleteAsync(TripId tripId)
    {
        await using var db = NewContext();
        var trip = await db.Trips.FindAsync([tripId], Ct);
        trip!.Delete(NowUtc, FakeCurrentUser.ActorId).IsSuccess.ShouldBeTrue();
        await db.SaveChangesAsync(Ct);
    }

    private static async Task<string?> ErrorCodeAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        return body.GetProperty("errorCode").GetString();
    }

    [Theory]
    [InlineData(AttachmentFileKind.Jpeg, "image/jpeg")]
    [InlineData(AttachmentFileKind.Pdf, "application/pdf")]
    public async Task Get_ReturnsTheStoredBytesWithTheSavedTypeAndTheSafetyHeaders(AttachmentFileKind kind, string contentType)
    {
        // Arrange
        await using var factory = CreateFactory();
        var tripId = await SeedInProgressAsync();
        var content = kind == AttachmentFileKind.Pdf ? Pdf(300) : Jpeg(300);
        content[100] = 7;
        var id = await AttachAsync(factory, tripId, kind, content);

        // Act
        var response = await BackOffice(factory).GetAsync(FileUrl(tripId.Value, id), Ct);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.ShouldBe(contentType);
        response.Headers.GetValues("X-Content-Type-Options").ShouldBe(["nosniff"]);
        response.Headers.GetValues("Content-Security-Policy").ShouldBe(["sandbox"]);
        response.Content.Headers.ContentDisposition.ShouldBeNull();
        (await response.Content.ReadAsByteArrayAsync(Ct)).ShouldBe(content);
    }

    [Fact]
    public async Task Get_AFileOfAnEndedTripOutsideTheDriversWindow_IsStillServed()
    {
        // Arrange
        await using var factory = CreateFactory();
        var tripId = await SeedEndedAsync(daysAgo: 20);
        var content = Jpeg(80);
        var id = await AttachAsync(factory, tripId, AttachmentFileKind.Jpeg, content);

        // Act
        var response = await BackOffice(factory).GetAsync(FileUrl(tripId.Value, id), Ct);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadAsByteArrayAsync(Ct)).ShouldBe(content);
    }

    [Fact]
    public async Task Get_UnknownRemovedMissingOrOtherTripAttachmentsAndDeletedTrips_Return404()
    {
        // Arrange
        await using var factory = CreateFactory();
        var tripId = await SeedInProgressAsync();
        var otherTripId = await SeedInProgressAsync(Guid.NewGuid());
        var deletedTripId = await SeedInProgressAsync(Guid.NewGuid());
        await DeleteAsync(deletedTripId);
        var removed = await AttachAsync(factory, tripId, AttachmentFileKind.Jpeg, Jpeg(), removed: true);
        var missing = await AttachAsync(factory, tripId, AttachmentFileKind.Jpeg, null);
        var ofOtherTrip = await AttachAsync(factory, otherTripId, AttachmentFileKind.Jpeg, Jpeg());
        var ofDeletedTrip = await AttachAsync(factory, deletedTripId, AttachmentFileKind.Jpeg, Jpeg());
        var client = BackOffice(factory);

        // Act
        var responses = new[]
        {
            await client.GetAsync(FileUrl(tripId.Value, Guid.NewGuid()), Ct),
            await client.GetAsync(FileUrl(Guid.NewGuid(), removed), Ct),
            await client.GetAsync(FileUrl(tripId.Value, removed), Ct),
            await client.GetAsync(FileUrl(tripId.Value, missing), Ct),
            await client.GetAsync(FileUrl(tripId.Value, ofOtherTrip), Ct),
            await client.GetAsync(FileUrl(deletedTripId.Value, ofDeletedTrip), Ct),
        };

        // Assert
        responses.ShouldAllBe(r => r.StatusCode == HttpStatusCode.NotFound);
        foreach (var response in responses)
        {
            (await ErrorCodeAsync(response)).ShouldBe("Operations.Attachment.NotFound");
        }
    }

    [Fact]
    public async Task Get_AnonymousCallerIs401AndADriverIs403_EvenOnHisOwnTrip()
    {
        // Arrange
        await using var factory = CreateFactory();
        var tripId = await SeedInProgressAsync();
        var id = await AttachAsync(factory, tripId, AttachmentFileKind.Jpeg, Jpeg());

        // Act
        var anonymous = await factory.CreateClient().GetAsync(FileUrl(tripId.Value, id), Ct);
        var driver = await DriverClient(factory).GetAsync(FileUrl(tripId.Value, id), Ct);

        // Assert
        anonymous.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        driver.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData("PUT")]
    [InlineData("DELETE")]
    [InlineData("POST")]
    [InlineData("PATCH")]
    public async Task TheBackOffice_HasNoRouteToAddOrRemoveAnAttachment(string method)
    {
        // Arrange
        await using var factory = CreateFactory();
        var tripId = await SeedInProgressAsync();
        var id = await AttachAsync(factory, tripId, AttachmentFileKind.Jpeg, Jpeg());
        var client = BackOffice(factory);

        // Act
        var onFile = await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), FileUrl(tripId.Value, id)), Ct);
        var onAttachment = await client.SendAsync(
            new HttpRequestMessage(
                new HttpMethod(method),
                $"/api/operations/backoffice/trips/{tripId.Value}/attachments/{id}?document=DeliveryNote")
            {
                Content = new ByteArrayContent(Jpeg()),
            },
            Ct);

        // Assert
        onFile.StatusCode.ShouldBeOneOf(HttpStatusCode.MethodNotAllowed, HttpStatusCode.NotFound);
        onAttachment.StatusCode.ShouldBeOneOf(HttpStatusCode.MethodNotAllowed, HttpStatusCode.NotFound);
        (await AttachmentsAsync()).ShouldHaveSingleItem().RemovedAt.ShouldBeNull();
    }
}
