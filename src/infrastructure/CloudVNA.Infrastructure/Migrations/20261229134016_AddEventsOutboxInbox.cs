using System;
using CloudVNA.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CloudVNA.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddEventsOutboxInbox : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "events");

            migrationBuilder.CreateTable(
                name: "inbox_message",
                schema: "events",
                columns: table => new
                {
                    consumer_name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    event_id = table.Column<Guid>(type: "uuid", nullable: false),
                    processed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_inbox_message", x => new { x.consumer_name, x.event_id });
                });

            migrationBuilder.CreateTable(
                name: "outbox_message",
                schema: "events",
                columns: table => new
                {
                    event_id = table.Column<Guid>(type: "uuid", nullable: false),
                    aggregate_type = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    aggregate_id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_type = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    schema_version = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    payload = table.Column<string>(type: "jsonb", nullable: false),
                    payload_sha256 = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    available_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    attempt_count = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    locked_by = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    locked_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_outbox_message", x => x.event_id);
                    table.CheckConstraint("ck_outbox_message_attempt_count", "\"attempt_count\" >= 0");
                    table.CheckConstraint("ck_outbox_message_lease_pair", "(\"locked_by\" IS NULL) = (\"locked_until\" IS NULL)");
                    table.CheckConstraint("ck_outbox_message_status", "\"status\" IN ('Pending', 'Dispatched', 'Failed', 'DeadLetter')");
                });

            migrationBuilder.CreateIndex(
                name: "ix_inbox_message_tenant_processed_at",
                schema: "events",
                table: "inbox_message",
                columns: new[] { "tenant_id", "processed_at" });

            migrationBuilder.CreateIndex(
                name: "ix_outbox_message_status_available_at",
                schema: "events",
                table: "outbox_message",
                columns: new[] { "status", "available_at" });

            migrationBuilder.Sql(RlsPolicySql.GrantSchemaUsage("events"));
            migrationBuilder.Sql(RlsPolicySql.EnableForTenantTable("events", "outbox_message"));
            migrationBuilder.Sql(RlsPolicySql.EnableForTenantTable("events", "inbox_message"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(RlsPolicySql.DisableForTenantTable("events", "inbox_message"));
            migrationBuilder.Sql(RlsPolicySql.DisableForTenantTable("events", "outbox_message"));
            migrationBuilder.Sql(RlsPolicySql.RevokeSchemaUsage("events"));

            migrationBuilder.DropTable(
                name: "inbox_message",
                schema: "events");

            migrationBuilder.DropTable(
                name: "outbox_message",
                schema: "events");

            migrationBuilder.DropSchema(
                name: "events");
        }
    }
}
