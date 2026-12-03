using System.Net.Http.Headers;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Shouldly;
using Priamus.Trips.IntegrationTesting;
using Priamus.Trips.Operations.Application.Abstractions;
using Priamus.Trips.Operations.Domain.Attachments;
using Priamus.Trips.Operations.Domain.Trips;
using Priamus.Trips.Operations.IntegrationTests.TestData;
using Priamus.Trips.Operations.Persistence;
using Priamus.Trips.Registry.Contracts;
using Priamus.Trips.SharedKernel.Time;
using Xunit;

namespace Priamus.Trips.Operations.IntegrationTests.Infrastructure;

/// <summary>
/// Base of the endpoint tests of the driver's attachments: a host with the registry replaced by
/// <see cref="FakeTripRegistry"/>, a clock fixed at 12:00 in Italy on 2026-06-15, the test authentication
/// scheme and attachment limits a test can lower; and the trips and the files those tests need.
/// </summary>
public abstract class AttachmentEndpointTestBase : OperationsIntegrationTestBase
{
    /// <summary>The fixed moment of the host's clock.</summary>
    protected static readonly DateTime NowUtc = new(2026, 6, 15, 10, 0, 0, DateTimeKind.Utc);

    /// <summary>Today in Italy at <see cref="NowUtc"/>.</summary>
    protected static readonly DateOnly Today = new(2026, 6, 15);

    /// <summary>The driver of the trips seeded by default.</summary>
    protected readonly Guid DriverId = Guid.NewGuid();

    private readonly FakeTripRegistry _registry = new();

    protected AttachmentEndpointTestBase(PostgresFixture fixture) : base(fixture)
    {
    }

    /// <summary>Cancellation token of the running test.</summary>
    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>A body that starts as a JPEG.</summary>
    protected static byte[] Jpeg(int length = 64) => Body([0xFF, 0xD8, 0xFF, 0xE0], length);

    /// <summary>A body that starts as a PDF.</summary>
    protected static byte[] Pdf(int length = 64) => Body("%PDF-1.4"u8.ToArray(), length);

    /// <summary>A body that starts as a PNG: a photo the server does not take.</summary>
    protected static byte[] Png(int length = 64) => Body([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A], length);

    private static byte[] Body(byte[] start, int length)
    {
        var body = new byte[Math.Max(length, start.Length)];
        start.CopyTo(body, 0);
        return body;
    }

    /// <summary>The URL of the attachment <paramref name="attachmentId"/> of a trip.</summary>
    protected static string UrlOf(Guid tripId, Guid attachmentId) =>
        $"/api/operations/driver/trips/{tripId}/attachments/{attachmentId}";

    /// <summary>Builds the host; <paramref name="limits"/> lowers the attachment limits.</summary>
    protected WebApplicationFactory<Program> CreateFactory(
        Action<AttachmentsOptions>? limits = null, Action<IServiceCollection>? configureServices = null) =>
        ApiFactory.Create(
            ConnectionString,
            services =>
            {
                services.RemoveAll<IClock>();
                services.AddSingleton<IClock>(new FixedClockStub(NowUtc));
                services.AddSingleton<ITripRegistry>(_registry);
                if (limits is not null)
                {
                    services.PostConfigure(limits);
                }

                configureServices?.Invoke(services);
            },
            useTestAuthentication: true);

    /// <summary>A client signed in as a driver (<see cref="DriverId"/> unless another is given).</summary>
    protected HttpClient DriverClient(WebApplicationFactory<Program> factory, Guid? driverId = null) =>
        TestCaller.DriverWith(driverId ?? DriverId).ApplyTo(factory.CreateClient());

    /// <summary>A PUT of <paramref name="body"/> to the attachment URL, with the declared <paramref name="contentType"/>.</summary>
    protected static HttpRequestMessage Put(
        Guid tripId, Guid attachmentId, string document, byte[] body, string contentType = "application/octet-stream") =>
        new(HttpMethod.Put, $"{UrlOf(tripId, attachmentId)}?document={document}")
        {
            Content = new ByteArrayContent(body) { Headers = { ContentType = MediaTypeHeaderValue.Parse(contentType) } },
        };

    /// <summary>The <c>detail</c> of a problem response, read so that the body can still be read again.</summary>
    protected static async Task<string?> DetailOfAsync(HttpResponseMessage response)
    {
        using var body = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        return body.RootElement.GetProperty("detail").GetString();
    }

    /// <summary>A new context on the test's database.</summary>
    protected OperationsDbContext NewContext() =>
        new(new DbContextOptionsBuilder<OperationsDbContext>().UseNpgsql(ConnectionString).Options);

    /// <summary>Saves <paramref name="trip"/> and returns its id.</summary>
    protected async Task<TripId> SaveAsync(Trip trip)
    {
        await using var db = NewContext();
        db.Trips.Add(trip);
        await db.SaveChangesAsync(Ct);
        return trip.Id;
    }

    /// <summary>Saves a trip in progress of the driver.</summary>
    protected Task<TripId> SeedInProgressAsync(Guid? driverId = null) =>
        SaveAsync(TripSeeder.BuildInProgress(
            TripId.New(), driverId ?? DriverId, Guid.NewGuid(), Guid.NewGuid(), null, null, null, Today,
            new TimeOnly(9, 0), NowUtc, FakeCurrentUser.ActorId));

    /// <summary>Saves a planned trip of the driver.</summary>
    protected Task<TripId> SeedPlannedAsync() =>
        SaveAsync(TripSeeder.BuildPlanned(
            TripId.New(), DriverId, Guid.NewGuid(), Guid.NewGuid(), null, null, null, NowUtc, FakeCurrentUser.ActorId));

    /// <summary>
    /// Saves a trip of <paramref name="driverId"/> (the default driver when not given) that ended
    /// <paramref name="daysAgo"/> days before today, whose contract required <paramref name="required"/> (nothing
    /// when not given); with <paramref name="accepted"/> the back office has accepted what it misses.
    /// </summary>
    protected Task<TripId> SeedEndedAsync(
        int daysAgo, string[]? required = null, bool accepted = false, Guid? driverId = null)
    {
        var trip = TripSeeder.Build(
            TripId.New(), driverId ?? DriverId, Guid.NewGuid(), Guid.NewGuid(), null, null, null, Today.AddDays(-daysAgo),
            new TimeOnly(8, 30), new TimeOnly(10, 0), null, null,
            TripSeeder.Priced(Priamus.Trips.Registry.Contracts.TripMeasureKind.StartAndEnd, 100m) with
            {
                RequiredDocuments = required ?? [],
            },
            number: 7, NowUtc, FakeCurrentUser.ActorId);
        if (accepted)
        {
            trip.AcceptIssue("Not coming.", NowUtc, FakeCurrentUser.ActorId, new HashSet<TripDocument>())
                .IsSuccess.ShouldBeTrue();
        }

        return SaveAsync(trip);
    }

    /// <summary>Keeps an attachment of <paramref name="document"/> on the trip, as if the driver had added it.</summary>
    protected async Task<Guid> AttachAsync(TripId tripId, TripDocument document)
    {
        var id = Guid.NewGuid();
        await using var db = NewContext();
        db.TripAttachments.Add(TripAttachment.Add(
            new TripAttachmentId(id), tripId, document, AttachmentFileKind.Jpeg, 10, NowUtc, FakeCurrentUser.ActorId));
        await db.SaveChangesAsync(Ct);
        return id;
    }

    /// <summary>Saves a trip in progress of the driver and marks it deleted.</summary>
    protected async Task<TripId> SeedDeletedAsync()
    {
        var trip = TripSeeder.BuildInProgress(
            TripId.New(), DriverId, Guid.NewGuid(), Guid.NewGuid(), null, null, null, Today,
            new TimeOnly(9, 0), NowUtc, FakeCurrentUser.ActorId);
        trip.Delete(NowUtc, FakeCurrentUser.ActorId).IsSuccess.ShouldBeTrue();
        return await SaveAsync(trip);
    }

    /// <summary>The trip's row as stored, deleted or not.</summary>
    protected async Task<Trip> TripAsync(TripId id)
    {
        await using var db = NewContext();
        return await db.Trips.IgnoreQueryFilters().AsNoTracking().SingleAsync(t => t.Id == id, Ct);
    }

    /// <summary>Every attachment row of the table, removed ones included.</summary>
    protected async Task<List<TripAttachment>> AttachmentsAsync()
    {
        await using var db = NewContext();
        return await db.TripAttachments.IgnoreQueryFilters().AsNoTracking().ToListAsync(Ct);
    }

    /// <summary>The bytes the host's store keeps for the attachment; <c>null</c> when it keeps none.</summary>
    protected static async Task<byte[]?> StoredAsync(
        WebApplicationFactory<Program> factory, TripId tripId, Guid attachmentId)
    {
        var store = factory.Services.GetRequiredService<IAttachmentStore>();
        await using var stream = await store.OpenAsync(AttachmentKey.For(tripId, attachmentId), Ct);
        if (stream is null)
        {
            return null;
        }

        using var copy = new MemoryStream();
        await stream.CopyToAsync(copy, Ct);
        return copy.ToArray();
    }
}
