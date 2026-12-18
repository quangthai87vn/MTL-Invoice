using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace MTLInvoice.Web.Migrations
{
    /// <inheritdoc />
    public partial class InvoiceBooks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Receipts_CompanyId_MailboxId",
                table: "Receipts");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CreatedAt",
                table: "ReviewTasks",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "Due",
                table: "ReviewTasks",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "HandlerId",
                table: "ReviewTasks",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Version",
                table: "ReviewTasks",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<long>(
                name: "Revision",
                table: "Companies",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<string>(
                name: "BuyerKey",
                table: "Invoices",
                type: "text",
                nullable: true,
                computedColumnSql: "lower(translate(normalize(\"Buyer\" || ' ' || \"BuyerTaxId\", NFD), U&'\\0111\\0110\\0300\\0301\\0303\\0309\\0323\\0302\\0306\\031B', 'dd'))",
                stored: true);

            migrationBuilder.AddColumn<string>(
                name: "CodeKey",
                table: "Invoices",
                type: "text",
                nullable: true,
                computedColumnSql: "lower(translate(normalize(\"Number\" || ' ' || \"Template\" || \"Series\", NFD), U&'\\0111\\0110\\0300\\0301\\0303\\0309\\0323\\0302\\0306\\031B', 'dd'))",
                stored: true);

            migrationBuilder.AddColumn<string>(
                name: "VendorKey",
                table: "Invoices",
                type: "text",
                nullable: true,
                computedColumnSql: "lower(translate(normalize(\"Seller\" || ' ' || \"SellerTaxId\", NFD), U&'\\0111\\0110\\0300\\0301\\0303\\0309\\0323\\0302\\0306\\031B', 'dd'))",
                stored: true);

            migrationBuilder.AddColumn<string>(
                name: "ItemKey",
                table: "InvoiceItems",
                type: "text",
                nullable: true,
                computedColumnSql: "lower(translate(normalize(\"Code\" || ' ' || \"Name\", NFD), U&'\\0111\\0110\\0300\\0301\\0303\\0309\\0323\\0302\\0306\\031B', 'dd'))",
                stored: true);

            migrationBuilder.AddUniqueConstraint(
                name: "AK_ReviewTasks_CompanyId_Id",
                table: "ReviewTasks",
                columns: new[] { "CompanyId", "Id" });

            migrationBuilder.CreateTable(
                name: "Changes",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    InvoiceId = table.Column<Guid>(type: "uuid", nullable: true),
                    TaskId = table.Column<Guid>(type: "uuid", nullable: true),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    At = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Before = table.Column<string>(type: "text", nullable: false),
                    After = table.Column<string>(type: "text", nullable: false),
                    Note = table.Column<string>(type: "text", nullable: false),
                    Due = table.Column<DateOnly>(type: "date", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Changes", x => x.Id);
                    table.CheckConstraint("one_resource", "num_nonnulls(\"InvoiceId\", \"TaskId\") = 1");
                    table.ForeignKey(
                        name: "FK_Changes_AspNetUsers_ActorId",
                        column: x => x.ActorId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Changes_Invoices_CompanyId_InvoiceId",
                        columns: x => new { x.CompanyId, x.InvoiceId },
                        principalTable: "Invoices",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Changes_ReviewTasks_CompanyId_TaskId",
                        columns: x => new { x.CompanyId, x.TaskId },
                        principalTable: "ReviewTasks",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Exports",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    Scope = table.Column<string>(type: "text", nullable: false),
                    MailboxId = table.Column<Guid>(type: "uuid", nullable: true),
                    Criteria = table.Column<string>(type: "text", nullable: false),
                    Stamp = table.Column<string>(type: "text", nullable: false),
                    Filename = table.Column<string>(type: "text", nullable: false),
                    Digest = table.Column<string>(type: "text", nullable: false),
                    Bills = table.Column<int>(type: "integer", nullable: false),
                    Lines = table.Column<int>(type: "integer", nullable: false),
                    Created = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Expires = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Exports", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Exports_AspNetUsers_ActorId",
                        column: x => x.ActorId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Exports_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "Companies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ReviewTasks_CompanyId_State_CreatedAt",
                table: "ReviewTasks",
                columns: new[] { "CompanyId", "State", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Receipts_CompanyId_MailboxId_ReceivedAt",
                table: "Receipts",
                columns: new[] { "CompanyId", "MailboxId", "ReceivedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Changes_ActorId",
                table: "Changes",
                column: "ActorId");

            migrationBuilder.CreateIndex(
                name: "IX_Changes_CompanyId_InvoiceId",
                table: "Changes",
                columns: new[] { "CompanyId", "InvoiceId" });

            migrationBuilder.CreateIndex(
                name: "IX_Changes_CompanyId_TaskId",
                table: "Changes",
                columns: new[] { "CompanyId", "TaskId" });

            migrationBuilder.CreateIndex(
                name: "IX_Exports_ActorId",
                table: "Exports",
                column: "ActorId");

            migrationBuilder.CreateIndex(
                name: "IX_Exports_CompanyId",
                table: "Exports",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_Exports_Expires",
                table: "Exports",
                column: "Expires");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Changes");

            migrationBuilder.DropTable(
                name: "Exports");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_ReviewTasks_CompanyId_Id",
                table: "ReviewTasks");

            migrationBuilder.DropIndex(
                name: "IX_ReviewTasks_CompanyId_State_CreatedAt",
                table: "ReviewTasks");

            migrationBuilder.DropIndex(
                name: "IX_Receipts_CompanyId_MailboxId_ReceivedAt",
                table: "Receipts");

            migrationBuilder.DropColumn(
                name: "BuyerKey",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "CodeKey",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "VendorKey",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "ItemKey",
                table: "InvoiceItems");

            migrationBuilder.DropColumn(
                name: "CreatedAt",
                table: "ReviewTasks");

            migrationBuilder.DropColumn(
                name: "Due",
                table: "ReviewTasks");

            migrationBuilder.DropColumn(
                name: "HandlerId",
                table: "ReviewTasks");

            migrationBuilder.DropColumn(
                name: "Version",
                table: "ReviewTasks");

            migrationBuilder.DropColumn(
                name: "Revision",
                table: "Companies");

            migrationBuilder.CreateIndex(
                name: "IX_Receipts_CompanyId_MailboxId",
                table: "Receipts",
                columns: new[] { "CompanyId", "MailboxId" });
        }
    }
}
