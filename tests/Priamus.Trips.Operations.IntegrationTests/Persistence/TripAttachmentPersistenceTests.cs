using Microsoft.EntityFrameworkCore;
using Npgsql;
using Priamus.Trips.Operations.Domain.Attachments;
using Priamus.Trips.Operations.Domain.Trips;
using Priamus.Trips.Operations.IntegrationTests.Infrastructure;
using Priamus.Trips.Operations.IntegrationTests.TestData;
using Priamus.Trips.Operations.Persistence;
using Priamus.Trips.SharedKernel.Security;
using Shouldly;
using Xunit;
using RegistryContracts = Priamus.Trips.Registry.Contracts;

namespace Priamus.Trips.Operations.IntegrationTests.Persistence;

/// <summary>
/// Persistence tests of the <see cref="TripAttachment"/> aggregate against the migrated
/// <c>operations.trip_attachments</c> table of a per-test database.
/// </summary>
public sealed class TripAttachmentPersistenceTests : OperationsIntegrationTestBase
{
    private static readonly DateOnly Day = new(2026, 11, 26);
    private static readonly DateTime AddedAt = new(2026, 11, 26, 9, 20, 0, DateTimeKind.Utc);
    private static readonly UserId User = new(Guid.NewGuid());

    public TripAttachmentPersistenceTests(PostgresFixture fixture) : base(fixture) { }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private OperationsDbContext NewContext() =>
        new(new DbContextOptionsBuilder<OperationsDbContext>().UseNpgsql(ConnectionString).Options);

    private static Trip NewEndedTrip() => TripSeeder.Build(
        TripId.New(),
        Guid.NewGuid(),
        Guid.NewGuid(),
        Guid.NewGuid(),
        null,
        null,
        null,
        Day,
        new TimeOnly(8, 30),
        new TimeOnly(10, 0),
        null,
        null,
        TripSeeder.Priced(RegistryContracts.TripMeasureKind.StartAndEnd, 100m) with
        {
            RequiredDocuments = ["DeliveryNote", "WasteForm"],
        },
        number: 7,
        AddedAt,
        User);

    private static TripAttachment NewAttachment(
        TripId tripId,
        TripDocument document = TripDocument.DeliverySlip,
        AttachmentFileKind fileKind = AttachmentFileKind.Pdf) => TripAttachment.Add(
        new TripAttachmentId(Guid.NewGuid()), tripId, document, fileKind, 2048, AddedAt, User);

    private async Task SaveAsync(params object[] entities)
    {
        await using var db = NewContext();
        db.AddRange(entities);
        await db.SaveChangesAsync(Ct);
    }

    private async Task<string?> ScalarAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(sql, connection);
        return (await command.ExecuteScalarAsync(Ct))?.ToString();
    }

    [Fact]
    public async Task Attachment_ReadBack_KeepsEveryMember_AndStoresTheEnumsByName()
    {
        // Arrange
        var trip = NewEndedTrip();
        var attachment = NewAttachment(trip.Id, TripDocument.WasteForm, AttachmentFileKind.Jpeg);
        await SaveAsync(trip, attachment);

        // Act
        await using var reader = NewContext();
        var read = await reader.TripAttachments.AsNoTracking().SingleAsync(a => a.Id == attachment.Id, Ct);

        // Assert
        read.TripId.ShouldBe(trip.Id);
        read.Document.ShouldBe(TripDocument.WasteForm);
        read.FileKind.ShouldBe(AttachmentFileKind.Jpeg);
        read.SizeBytes.ShouldBe(2048);
        read.AddedAt.ShouldBe(AddedAt);
        read.AddedBy.ShouldBe(User);
        read.RemovedAt.ShouldBeNull();
        read.RemovedBy.ShouldBeNull();
        (await ScalarAsync("SELECT document FROM operations.trip_attachments")).ShouldBe("WasteForm");
        (await ScalarAsync("SELECT file_kind FROM operations.trip_attachments")).ShouldBe("Jpeg");
    }

    [Fact]
    public async Task RemovedAttachment_StaysInTheTable_AndNoQueryReturnsItByDefault()
    {
        // Arrange
        var trip = NewEndedTrip();
        var kept = NewAttachment(trip.Id);
        var removed = NewAttachment(trip.Id, TripDocument.DeliveryNote);
        await SaveAsync(trip, kept, removed);
        var removedAt = AddedAt.AddHours(2);
        var removedBy = new UserId(Guid.NewGuid());

        await using (var writer = NewContext())
        {
            var loaded = await writer.TripAttachments.SingleAsync(a => a.Id == removed.Id, Ct);
            loaded.Remove(removedAt, removedBy);
            await writer.SaveChangesAsync(Ct);
        }

        // Act
        await using var reader = NewContext();
        var visible = await reader.TripAttachments.AsNoTracking().Select(a => a.Id).ToListAsync(Ct);
        var all = await reader.TripAttachments.IgnoreQueryFilters().AsNoTracking()
            .SingleAsync(a => a.Id == removed.Id, Ct);

        // Assert
        visible.ShouldBe([kept.Id]);
        all.RemovedAt.ShouldBe(removedAt);
        all.RemovedBy.ShouldBe(removedBy);
    }

    [Fact]
    public async Task AddingAndRemovingAnAttachment_LeavesTheEndedTripRowUntouched()
    {
        // Arrange
        var trip = NewEndedTrip();
        await SaveAsync(trip);
        var rowBefore = await ScalarAsync(
            "SELECT xmin::text || '|' || version || '|' || number || '|' || total || '|' || required_documents::text " +
            "FROM operations.trips");

        // Act
        var attachment = NewAttachment(trip.Id, TripDocument.DeliveryNote, AttachmentFileKind.Jpeg);
        await SaveAsync(attachment);
        await using (var writer = NewContext())
        {
            var loaded = await writer.TripAttachments.SingleAsync(a => a.Id == attachment.Id, Ct);
            loaded.Remove(AddedAt.AddHours(1), User);
            await writer.SaveChangesAsync(Ct);
        }

        // Assert
        var rowAfter = await ScalarAsync(
            "SELECT xmin::text || '|' || version || '|' || number || '|' || total || '|' || required_documents::text " +
            "FROM operations.trips");
        rowAfter.ShouldBe(rowBefore);
        await using var reader = NewContext();
        var read = await reader.Trips.AsNoTracking().SingleAsync(t => t.Id == trip.Id, Ct);
        read.Version.ShouldBe(trip.Version);
        read.RequiredDocuments.ShouldBe(["DeliveryNote", "WasteForm"]);
    }

    [Fact]
    public async Task Attachment_OfAnUnknownTrip_IsRefusedByTheForeignKey()
    {
        var orphan = NewAttachment(TripId.New());

        var save = () => SaveAsync(orphan);

        var failure = await Should.ThrowAsync<DbUpdateException>(save);
        failure.InnerException.ShouldBeOfType<PostgresException>()
            .ConstraintName.ShouldBe("fk_trip_attachments_trips_trip_id");
    }

    [Theory]
    [InlineData("DailySummary", "Pdf", "chk_trip_attachments_document")]
    [InlineData("DeliveryNote", "Png", "chk_trip_attachments_file_kind")]
    public async Task Attachment_WithAnUnknownDocumentOrFileKind_IsRefusedByTheCheck(
        string document, string fileKind, string constraint)
    {
        var trip = NewEndedTrip();
        await SaveAsync(trip);

        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(
            "INSERT INTO operations.trip_attachments (id, trip_id, document, file_kind, size_bytes, added_at, added_by) " +
            "VALUES (@id, @trip, @document, @kind, 1, now(), @by)",
            connection);
        command.Parameters.AddWithValue("id", Guid.NewGuid());
        command.Parameters.AddWithValue("trip", trip.Id.Value);
        command.Parameters.AddWithValue("document", document);
        command.Parameters.AddWithValue("kind", fileKind);
        command.Parameters.AddWithValue("by", User.Value);

        var failure = await Should.ThrowAsync<PostgresException>(() => command.ExecuteNonQueryAsync(Ct));

        failure.ConstraintName.ShouldBe(constraint);
    }
}
