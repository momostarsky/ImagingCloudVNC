using System;
using CloudVNA.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CloudVNA.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddStorageQuotaReservation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "storage_quota_reservation",
                schema: "storage",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    storage_profile_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reservation_key = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    requested_bytes = table.Column<long>(type: "bigint", nullable: false),
                    confirmed_bytes = table.Column<long>(type: "bigint", nullable: true),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    confirmed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    released_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_storage_quota_reservation", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_storage_quota_confirmed", "\"confirmed_bytes\" IS NULL OR (\"confirmed_bytes\" > 0 AND \"confirmed_bytes\" <= \"requested_bytes\")");
                    table.CheckConstraint("ck_storage_quota_expiry", "\"expires_at\" > \"created_at\"");
                    table.CheckConstraint("ck_storage_quota_key", "\"reservation_key\" ~ '^[A-Za-z0-9][A-Za-z0-9:_-]{0,127}$'");
                    table.CheckConstraint("ck_storage_quota_released", "(\"status\" = 'Released' AND \"released_at\" IS NOT NULL) OR (\"status\" <> 'Released' AND \"released_at\" IS NULL)");
                    table.CheckConstraint("ck_storage_quota_requested_positive", "\"requested_bytes\" > 0");
                    table.CheckConstraint("ck_storage_quota_status", "\"status\" IN ('Reserved', 'Confirmed', 'Released', 'Expired')");
                    table.CheckConstraint("ck_storage_quota_status_fields", "(\"status\" = 'Confirmed' AND \"confirmed_bytes\" IS NOT NULL AND \"confirmed_at\" IS NOT NULL) OR (\"status\" <> 'Confirmed' AND \"confirmed_bytes\" IS NULL AND \"confirmed_at\" IS NULL)");
                    table.ForeignKey(
                        name: "fk_storage_quota_reservation_profile",
                        columns: x => new { x.tenant_id, x.storage_profile_id },
                        principalSchema: "storage",
                        principalTable: "storage_profile",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_storage_quota_reservation_profile_status",
                schema: "storage",
                table: "storage_quota_reservation",
                columns: new[] { "tenant_id", "storage_profile_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ux_storage_quota_reservation_tenant_key",
                schema: "storage",
                table: "storage_quota_reservation",
                columns: new[] { "tenant_id", "reservation_key" },
                unique: true);

            migrationBuilder.Sql("""
                ALTER TABLE storage.storage_quota_reservation
                    ADD CONSTRAINT fk_storage_quota_reservation_tenant FOREIGN KEY (tenant_id)
                    REFERENCES tenancy.tenant (id) ON DELETE RESTRICT;
                """);
            migrationBuilder.Sql(RlsPolicySql.EnableForTenantTable("storage", "storage_quota_reservation"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(RlsPolicySql.DisableForTenantTable("storage", "storage_quota_reservation"));
            migrationBuilder.DropTable(
                name: "storage_quota_reservation",
                schema: "storage");
        }
    }
}
