using Microsoft.EntityFrameworkCore;
using Priamus.Trips.IntegrationTesting;
using Priamus.Trips.Operations.Domain.Attachments;
using Priamus.Trips.Operations.Domain.Issues;
using Priamus.Trips.Operations.Domain.Trips;
using Priamus.Trips.Operations.Features;
using Priamus.Trips.Operations.IntegrationTests.Infrastructure;
using Priamus.Trips.Operations.IntegrationTests.TestData;
using Priamus.Trips.Operations.Persistence;
using Shouldly;
using Xunit;
using RegistryContracts = Priamus.Trips.Registry.Contracts;

namespace Priamus.Trips.Operations.IntegrationTests.Features;

/// <summary>
/// Keeps the SQL form of the issue rule (<c>WhereOpenIssue</c>) and its form in memory
/// (<c>TripIssue.IsOpen</c>) in agreement, on every combination of required and attached documents.
/// </summary>
public sealed class TripIssueQueriesTests : OperationsIntegrationTestBase
{
    private static readonly DateTime NowUtc = new(2026, 6, 15, 10, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly Day = new(2026, 6, 10);
    private static readonly TripDocument[] AllDocuments = Enum.GetValues<TripDocument>();

    public TripIssueQueriesTests(PostgresFixture fixture) : base(fixture)
    {
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string[][] RequiredSets =>
    [
        .. Enumerable.Range(0, 1 << AllDocuments.Length)
            .Select(mask => AllDocuments.Where((_, i) => (mask & (1 << i)) != 0).Select(d => d.ToString()).ToArray()),
    ];

    private static Trip Ended(long number, string[] required) =>
        TripSeeder.Build(
            TripId.New(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, null, null,
            Day, new TimeOnly(8, 0), new TimeOnly(10, 0), null, null,
            TripSeeder.Priced(RegistryContracts.TripMeasureKind.StartAndEnd, total: 60m) with
            {
                RequiredDocuments = required,
            },
            number, NowUtc, FakeCurrentUser.ActorId);

    private static TripAttachment Attachment(Trip trip, TripDocument document, bool removed = false)
    {
        var attachment = TripAttachment.Add(
            new TripAttachmentId(Guid.NewGuid()), trip.Id, document, AttachmentFileKind.Jpeg, 64, NowUtc,
            FakeCurrentUser.ActorId);
        if (removed)
        {
            attachment.Remove(NowUtc, FakeCurrentUser.ActorId);
        }

        return attachment;
    }

    [Fact]
    public async Task WhereOpenIssue_AgreesWithTripIssueOnEveryCase()
    {
        // Arrange: every set of required documents against every set of attached ones, each attached
        // document once live and once removed, plus an accepted trip, a trip in progress and a planned one.
        await using var db = new OperationsDbContext(
            new DbContextOptionsBuilder<OperationsDbContext>().UseNpgsql(ConnectionString).Options);
        var expected = new Dictionary<TripId, bool>();
        var attachedOf = new Dictionary<TripId, HashSet<TripDocument>>();
        long number = 0;

        foreach (var required in RequiredSets)
        {
            foreach (var attachedSet in RequiredSets.Select(r => r.Select(Enum.Parse<TripDocument>).ToHashSet()))
            {
                var trip = Ended(++number, required);
                db.Trips.Add(trip);
                db.TripAttachments.AddRange(attachedSet.Select(d => Attachment(trip, d)));
                db.TripAttachments.AddRange(AllDocuments.Except(attachedSet).Select(d => Attachment(trip, d, removed: true)));
                attachedOf[trip.Id] = attachedSet;
            }

            var accepted = Ended(++number, required);
            db.Trips.Add(accepted);
            attachedOf[accepted.Id] = [];
            if (TripIssue.MissingDocuments(accepted, attachedOf[accepted.Id]).Count > 0)
            {
                accepted.AcceptIssue("Mai arrivato.", NowUtc, FakeCurrentUser.ActorId, attachedOf[accepted.Id])
                    .IsSuccess.ShouldBeTrue();
            }
        }

        var inProgress = TripSeeder.BuildInProgress(
            TripId.New(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, null, null, Day, new TimeOnly(8, 0),
            NowUtc, FakeCurrentUser.ActorId);
        var planned = TripSeeder.BuildPlanned(
            TripId.New(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, null, null, NowUtc,
            FakeCurrentUser.ActorId);
        db.Trips.AddRange(inProgress, planned);
        attachedOf[inProgress.Id] = [];
        attachedOf[planned.Id] = [];
        await db.SaveChangesAsync(Ct);

        // Act
        var trips = await db.Trips.AsNoTracking().ToListAsync(Ct);
        var inSql = (await db.Trips.AsNoTracking().WhereOpenIssue(db).Select(t => t.Id).ToListAsync(Ct)).ToHashSet();

        // Assert
        trips.Count.ShouldBe(RequiredSets.Length * (RequiredSets.Length + 1) + 2);
        foreach (var trip in trips)
        {
            inSql.Contains(trip.Id).ShouldBe(
                TripIssue.IsOpen(trip, attachedOf[trip.Id]),
                $"trip {trip.Number} requiring [{string.Join(",", trip.RequiredDocuments)}] with [{string.Join(",", attachedOf[trip.Id])}] attached");
        }

        inSql.Count.ShouldBeGreaterThan(0);
        inSql.Count.ShouldBeLessThan(trips.Count);
    }
}
