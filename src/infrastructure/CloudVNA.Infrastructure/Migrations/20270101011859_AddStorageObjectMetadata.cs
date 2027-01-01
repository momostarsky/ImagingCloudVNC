using System;
using CloudVNA.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CloudVNA.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddStorageObjectMetadata : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "storage_object",
                schema: "storage",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    storage_profile_id = table.Column<Guid>(type: "uuid", nullable: false),
                    bucket = table.Column<string>(type: "character varying(63)", maxLength: 63, nullable: false),
                    object_key = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    object_version_id = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: false),
                    byte_size = table.Column<long>(type: "bigint", nullable: false),
                    sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    etag = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    encryption_mode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    key_id = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    alg_version = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    nonce = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    tag = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_storage_object", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_storage_object_byte_size", "\"byte_size\" >= 0");
                    table.CheckConstraint("ck_storage_object_encryption_mode", "\"encryption_mode\" IN ('SseKms', 'EnvelopeAesGcm')");
                    table.CheckConstraint("ck_storage_object_encryption_refs", "\"key_id\" <> '' AND \"alg_version\" <> ''");
                    table.CheckConstraint("ck_storage_object_envelope_fields", "(\"encryption_mode\" = 'SseKms' AND \"nonce\" IS NULL AND \"tag\" IS NULL) OR (\"encryption_mode\" = 'EnvelopeAesGcm' AND \"alg_version\" = 'AES-256-GCM:v1' AND \"nonce\" IS NOT NULL AND \"tag\" IS NOT NULL AND \"nonce\" ~ '^[A-Za-z0-9+/]{16}$' AND \"tag\" ~ '^[A-Za-z0-9+/]{22}==$')");
                    table.CheckConstraint("ck_storage_object_etag", "(\"etag\" COLLATE \"C\") ~ '^[!#-~]+$'");
                    table.CheckConstraint("ck_storage_object_object_key", "\"object_key\" ~ ('^(?:[A-Za-z0-9][A-Za-z0-9_-]*/(?:[A-Za-z0-9_-]+/)*)?tenants/' || \"tenant_id\"::text || '/objects/' || \"id\"::text || '$') AND char_length(\"object_key\") <= 217");
                    table.CheckConstraint("ck_storage_object_object_version_id", "(\"object_version_id\" COLLATE \"C\") ~ '^[!-~]+$'");
                    table.CheckConstraint("ck_storage_object_sha256", "\"sha256\" ~ '^[0-9a-f]{64}$'");
                    table.ForeignKey(
                        name: "fk_storage_object_profile",
                        columns: x => new { x.tenant_id, x.storage_profile_id },
                        principalSchema: "storage",
                        principalTable: "storage_profile",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_storage_object_tenant_profile",
                schema: "storage",
                table: "storage_object",
                columns: new[] { "tenant_id", "storage_profile_id" });

            migrationBuilder.CreateIndex(
                name: "ux_storage_object_tenant_bucket_key_version",
                schema: "storage",
                table: "storage_object",
                columns: new[] { "tenant_id", "bucket", "object_key", "object_version_id" },
                unique: true);

            migrationBuilder.Sql("""
                ALTER TABLE storage.storage_object
                    ADD CONSTRAINT fk_storage_object_tenant FOREIGN KEY (tenant_id)
                    REFERENCES tenancy.tenant (id) ON DELETE RESTRICT;
                """);
            migrationBuilder.Sql(RlsPolicySql.EnableForTenantTable("storage", "storage_object"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(RlsPolicySql.DisableForTenantTable("storage", "storage_object"));
            migrationBuilder.DropTable(
                name: "storage_object",
                schema: "storage");
        }
    }
}
