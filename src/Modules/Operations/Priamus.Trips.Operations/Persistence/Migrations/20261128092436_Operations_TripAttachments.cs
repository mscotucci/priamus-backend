using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Priamus.Trips.Operations.Persistence.Migrations;

/// <inheritdoc />
public partial class Operations_TripAttachments : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "trip_attachments",
            schema: "operations",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                trip_id = table.Column<Guid>(type: "uuid", nullable: false),
                document = table.Column<string>(type: "text", nullable: false),
                file_kind = table.Column<string>(type: "text", nullable: false),
                size_bytes = table.Column<long>(type: "bigint", nullable: false),
                added_at = table.Column<DateTime>(type: "timestamptz", nullable: false),
                added_by = table.Column<Guid>(type: "uuid", nullable: false),
                removed_at = table.Column<DateTime>(type: "timestamptz", nullable: true),
                removed_by = table.Column<Guid>(type: "uuid", nullable: true),
                version = table.Column<int>(type: "integer", nullable: false, defaultValue: 0)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_trip_attachments", x => x.id);
                table.CheckConstraint("chk_trip_attachments_document", "document IN ('DeliveryNote', 'DeliverySlip', 'WasteForm')");
                table.CheckConstraint("chk_trip_attachments_file_kind", "file_kind IN ('Jpeg', 'Pdf')");
                table.ForeignKey(
                    name: "fk_trip_attachments_trips_trip_id",
                    column: x => x.trip_id,
                    principalSchema: "operations",
                    principalTable: "trips",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_trip_attachments_trip_id",
            schema: "operations",
            table: "trip_attachments",
            column: "trip_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "trip_attachments",
            schema: "operations");
    }
}
