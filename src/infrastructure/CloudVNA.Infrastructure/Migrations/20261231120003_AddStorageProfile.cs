using System;
using CloudVNA.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CloudVNA.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddStorageProfile : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "storage");

            migrationBuilder.CreateTable(
                name: "storage_profile",
                schema: "storage",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    provider_type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    endpoint = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false),
                    region = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    bucket_name = table.Column<string>(type: "character varying(63)", maxLength: 63, nullable: false),
                    key_prefix = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false, defaultValue: ""),
                    credential_secret_ref = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    encryption_mode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    encryption_key_ref = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    default_for_new_objects = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    read_enabled = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    write_enabled = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    lifecycle_class = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false, defaultValue: "Active"),
                    capacity_limit_bytes = table.Column<long>(type: "bigint", nullable: true),
                    object_count_limit = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_storage_profile", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_storage_profile_active_flags", "\"status\" <> 'Active' OR \"read_enabled\" OR \"write_enabled\"");
                    table.CheckConstraint("ck_storage_profile_capacity", "\"capacity_limit_bytes\" IS NULL OR \"capacity_limit_bytes\" > 0");
                    table.CheckConstraint("ck_storage_profile_default_flags", "NOT \"default_for_new_objects\" OR (\"status\" = 'Active' AND \"write_enabled\")");
                    table.CheckConstraint("ck_storage_profile_encryption", "\"encryption_mode\" IN ('SseKms', 'EnvelopeAesGcm')");
                    table.CheckConstraint("ck_storage_profile_lifecycle", "\"lifecycle_class\" IN ('Standard', 'InfrequentAccess', 'Archive')");
                    table.CheckConstraint("ck_storage_profile_object_limit", "\"object_count_limit\" IS NULL OR \"object_count_limit\" > 0");
                    table.CheckConstraint("ck_storage_profile_provider_v1", "\"provider_type\" = 'S3'");
                    table.CheckConstraint("ck_storage_profile_status", "\"status\" IN ('Active', 'Disabled')");
                });

            migrationBuilder.CreateIndex(
                name: "ix_storage_profile_tenant_status",
                schema: "storage",
                table: "storage_profile",
                columns: new[] { "tenant_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ux_storage_profile_tenant_default_active",
                schema: "storage",
                table: "storage_profile",
                column: "tenant_id",
                unique: true,
                filter: "\"default_for_new_objects\" AND \"status\" = 'Active'");

            migrationBuilder.CreateIndex(
                name: "ux_storage_profile_tenant_name",
                schema: "storage",
                table: "storage_profile",
                columns: new[] { "tenant_id", "name" },
                unique: true);

            migrationBuilder.Sql("""
                ALTER TABLE storage.storage_profile
                    ADD CONSTRAINT fk_storage_profile_tenant FOREIGN KEY (tenant_id)
                    REFERENCES tenancy.tenant (id) ON DELETE RESTRICT;
                """);
            migrationBuilder.Sql(RlsPolicySql.GrantSchemaUsage("storage"));
            migrationBuilder.Sql(RlsPolicySql.EnableForTenantTable("storage", "storage_profile"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(RlsPolicySql.DisableForTenantTable("storage", "storage_profile"));
            migrationBuilder.Sql(RlsPolicySql.RevokeSchemaUsage("storage"));
            migrationBuilder.DropTable(
                name: "storage_profile",
                schema: "storage");
            migrationBuilder.DropSchema(
                name: "storage");
        }
    }
}
