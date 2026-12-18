using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MTLInvoice.Web.Migrations
{
    /// <inheritdoc />
    public partial class SystemGovernance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Invitations_Companies_CompanyId",
                table: "Invitations");

            migrationBuilder.AddColumn<Guid>(
                name: "RequestedSession",
                table: "Runs",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "AdminVersion",
                table: "Mailboxes",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CreatedAt",
                table: "Mailboxes",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CreatedByUserId",
                table: "Mailboxes",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "UpdatedAt",
                table: "Mailboxes",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "UpdatedByUserId",
                table: "Mailboxes",
                type: "uuid",
                nullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "CompanyId",
                table: "Invitations",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "DeliveredAt",
                table: "Invitations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Grants",
                table: "Invitations",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Name",
                table: "Invitations",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "After",
                table: "Events",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Before",
                table: "Events",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Reason",
                table: "Events",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "AdminVersion",
                table: "Companies",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CreatedAt",
                table: "Companies",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CreatedByUserId",
                table: "Companies",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "UpdatedAt",
                table: "Companies",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "UpdatedByUserId",
                table: "Companies",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "AdminVersion",
                table: "AspNetUsers",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CreatedAt",
                table: "AspNetUsers",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CreatedByUserId",
                table: "AspNetUsers",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SystemRole",
                table: "AspNetUsers",
                type: "text",
                nullable: false,
                defaultValue: "None");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "UpdatedAt",
                table: "AspNetUsers",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "UpdatedByUserId",
                table: "AspNetUsers",
                type: "uuid",
                nullable: true);

            // Copy before dropping the P5 flag. Scoped grants remain scoped until explicit conversion.
            migrationBuilder.Sql("""
                UPDATE "AspNetUsers" SET "SystemRole"='SuperAdmin' WHERE "SuperAdmin";
                DO $$ BEGIN
                  IF EXISTS (SELECT FROM "AspNetUsers" WHERE ("SystemRole"='SuperAdmin') IS DISTINCT FROM "SuperAdmin")
                  THEN RAISE EXCEPTION 'P5 role mismatch'; END IF;
                END $$;
                UPDATE "Invitations" SET "DeliveredAt"=now() WHERE "Closed" IS NULL;
                UPDATE "Invitations" SET "Closed"=now() WHERE "Closed" IS NULL AND "Role"='Admin';
                UPDATE "Runs" SET "State"='Cancelled', "FinishedAt"=now()
                  WHERE "FinishedAt" IS NULL AND "RequestedBy" IS NOT NULL;
                DELETE FROM "Sessions";
                UPDATE "Exports" SET "Expires"=now() WHERE "Expires">now();
                """);
            migrationBuilder.DropColumn(name: "SuperAdmin", table: "AspNetUsers");

            migrationBuilder.CreateIndex(
                name: "IX_Events_ActorId_At",
                table: "Events",
                columns: new[] { "ActorId", "At" });

            migrationBuilder.AddCheckConstraint(
                name: "system_role",
                table: "AspNetUsers",
                sql: "\"SystemRole\" IN ('None','Admin','SuperAdmin')");

            migrationBuilder.AddForeignKey(
                name: "FK_Invitations_Companies_CompanyId",
                table: "Invitations",
                column: "CompanyId",
                principalTable: "Companies",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) =>
            throw new NotSupportedException("Restore the verified P5 snapshot into a fresh project to preserve P6 assignments and audit history.");
    }

}
