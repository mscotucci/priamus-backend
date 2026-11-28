using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Priamus.Trips.Operations.Domain.Attachments;
using Priamus.Trips.Operations.Domain.Trips;
using Priamus.Trips.Operations.Persistence.Converters;

namespace Priamus.Trips.Operations.Persistence.Configurations;

/// <summary>
/// EF Core Fluent configuration for the <see cref="TripAttachment"/> aggregate root.
/// Maps to the <c>operations.trip_attachments</c> table: the data of a file kept in the attachment store.
/// </summary>
internal sealed class TripAttachmentConfiguration : IEntityTypeConfiguration<TripAttachment>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<TripAttachment> builder)
    {
        builder.ToTable("trip_attachments", "operations", t =>
        {
            t.HasCheckConstraint(
                "chk_trip_attachments_document",
                "document IN ('DeliveryNote', 'DeliverySlip', 'WasteForm')");
            t.HasCheckConstraint(
                "chk_trip_attachments_file_kind",
                "file_kind IN ('Jpeg', 'Pdf')");
        });

        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id)
            .HasConversion(new TripAttachmentIdConverter())
            .HasColumnName("id")
            .HasColumnType("uuid")
            .ValueGeneratedNever();

        builder.Property(a => a.TripId)
            .HasConversion(new TripIdConverter())
            .HasColumnName("trip_id")
            .HasColumnType("uuid")
            .IsRequired();

        builder.Property(a => a.Document)
            .HasConversion<string>()
            .HasColumnName("document")
            .HasColumnType("text")
            .IsRequired();

        builder.Property(a => a.FileKind)
            .HasConversion<string>()
            .HasColumnName("file_kind")
            .HasColumnType("text")
            .IsRequired();

        builder.Property(a => a.SizeBytes)
            .HasColumnName("size_bytes")
            .HasColumnType("bigint")
            .IsRequired();

        builder.Property(a => a.AddedAt)
            .HasColumnName("added_at")
            .HasColumnType("timestamptz")
            .IsRequired();

        builder.Property(a => a.AddedBy)
            .HasConversion(new UserIdConverter())
            .HasColumnName("added_by")
            .HasColumnType("uuid")
            .IsRequired();

        builder.Property(a => a.RemovedAt)
            .HasColumnName("removed_at")
            .HasColumnType("timestamptz");

        builder.Property(a => a.RemovedBy)
            .HasConversion(new UserIdConverter())
            .HasColumnName("removed_by")
            .HasColumnType("uuid");

        // A removed attachment stays in the table; no query of the module returns it.
        builder.HasQueryFilter(a => a.RemovedAt == null);

        builder.Property(a => a.Version)
            .HasColumnName("version")
            .HasColumnType("integer")
            .IsConcurrencyToken()
            .HasDefaultValue(0);

        // A trip is never deleted from the table, so its attachments are never cascaded away.
        builder.HasOne<Trip>()
            .WithMany()
            .HasForeignKey(a => a.TripId)
            .HasConstraintName("fk_trip_attachments_trips_trip_id")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(a => a.TripId)
            .HasDatabaseName("ix_trip_attachments_trip_id");
    }
}
