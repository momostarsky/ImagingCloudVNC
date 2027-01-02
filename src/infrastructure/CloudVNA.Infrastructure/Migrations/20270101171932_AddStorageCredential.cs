using System;
using CloudVNA.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CloudVNA.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddStorageCredential : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "storage_credential",
                schema: "storage",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    storage_profile_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version_no = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    key_id = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    algorithm_version = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    nonce = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ciphertext = table.Column<string>(type: "character varying(16384)", maxLength: 16384, nullable: false),
                    tag = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    activated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    retired_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    overlap_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_storage_credential", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_storage_credential_algorithm", "\"algorithm_version\" = 'AES-256-GCM:v1'");
                    table.CheckConstraint("ck_storage_credential_envelope", "\"key_id\" <> '' AND char_length(\"key_id\") <= 512 AND \"nonce\" ~ '^[A-Za-z0-9+/]{16}$' AND \"tag\" ~ '^[A-Za-z0-9+/]{22}==$' AND \"ciphertext\" ~ '^[A-Za-z0-9+/]+={0,2}$' AND char_length(\"ciphertext\") <= 16384");
                    table.CheckConstraint("ck_storage_credential_overlap", "(\"status\" = 'Draining' AND \"overlap_until\" IS NOT NULL) OR (\"status\" <> 'Draining' AND \"overlap_until\" IS NULL)");
                    table.CheckConstraint("ck_storage_credential_retired", "(\"status\" IN ('Superseded', 'Revoked') AND \"retired_at\" IS NOT NULL) OR (\"status\" IN ('Active', 'Draining') AND \"retired_at\" IS NULL)");
                    table.CheckConstraint("ck_storage_credential_status", "\"status\" IN ('Active', 'Draining', 'Superseded', 'Revoked')");
                    table.CheckConstraint("ck_storage_credential_version", "\"version_no\" > 0");
                    table.ForeignKey(
                        name: "fk_storage_credential_profile",
                        columns: x => new { x.tenant_id, x.storage_profile_id },
                        principalSchema: "storage",
                        principalTable: "storage_profile",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_storage_credential_profile_status",
                schema: "storage",
                table: "storage_credential",
                columns: new[] { "tenant_id", "storage_profile_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ux_storage_credential_profile_active",
                schema: "storage",
                table: "storage_credential",
                columns: new[] { "tenant_id", "storage_profile_id" },
                unique: true,
                filter: "\"status\" = 'Active'");

            migrationBuilder.CreateIndex(
                name: "ux_storage_credential_profile_version",
                schema: "storage",
                table: "storage_credential",
                columns: new[] { "tenant_id", "storage_profile_id", "version_no" },
                unique: true);

            migrationBuilder.Sql("""
                ALTER TABLE storage.storage_credential
                    ADD CONSTRAINT fk_storage_credential_tenant FOREIGN KEY (tenant_id)
                    REFERENCES tenancy.tenant (id) ON DELETE RESTRICT;
                """);
            migrationBuilder.Sql(RlsPolicySql.EnableForTenantTable("storage", "storage_credential"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(RlsPolicySql.DisableForTenantTable("storage", "storage_credential"));
            migrationBuilder.DropTable(
                name: "storage_credential",
                schema: "storage");
        }
    }
}
