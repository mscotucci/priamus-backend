using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Priamus.Trips.Operations.Persistence.Migrations;

/// <inheritdoc />
public partial class Operations_TripIssueAcceptance : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "issue_acceptance_reason",
            schema: "operations",
            table: "trips",
            type: "text",
            nullable: true);

        migrationBuilder.AddColumn<DateTime>(
            name: "issue_accepted_at",
            schema: "operations",
            table: "trips",
            type: "timestamptz",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "issue_accepted_by",
            schema: "operations",
            table: "trips",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddCheckConstraint(
            name: "chk_trips_issue_accepted",
            schema: "operations",
            table: "trips",
            sql: "(issue_accepted_at IS NULL) = (issue_accepted_by IS NULL) AND (issue_accepted_at IS NULL) = (issue_acceptance_reason IS NULL)");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "chk_trips_issue_accepted",
            schema: "operations",
            table: "trips");

        migrationBuilder.DropColumn(
            name: "issue_acceptance_reason",
            schema: "operations",
            table: "trips");

        migrationBuilder.DropColumn(
            name: "issue_accepted_at",
            schema: "operations",
            table: "trips");

        migrationBuilder.DropColumn(
            name: "issue_accepted_by",
            schema: "operations",
            table: "trips");
    }
}
