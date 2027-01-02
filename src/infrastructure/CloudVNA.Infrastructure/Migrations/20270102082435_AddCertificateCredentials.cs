using System;
using CloudVNA.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CloudVNA.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCertificateCredentials : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "identity");

            migrationBuilder.CreateTable(
                name: "certificate_credential",
                schema: "identity",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    gateway_id = table.Column<Guid>(type: "uuid", nullable: false),
                    certificate_der = table.Column<byte[]>(type: "bytea", nullable: false),
                    der_sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    serial_number = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    issuer_dn = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    subject_dn = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    not_before = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    not_after = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    activated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    revoked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    revocation_reason = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    supersedes_credential_id = table.Column<Guid>(type: "uuid", nullable: true),
                    overlap_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_certificate_credential", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_certificate_credential_der_sha256", "\"der_sha256\" ~ '^[0-9a-f]{64}$'");
                    table.CheckConstraint("ck_certificate_credential_serial", "char_length(\"serial_number\") BETWEEN 1 AND 64");
                    table.CheckConstraint("ck_certificate_credential_status", "\"status\" IN ('PendingActivation','Active','Revoked','Expired','Superseded')");
                    table.CheckConstraint("ck_certificate_credential_validity", "\"not_after\" > \"not_before\"");
                });

            migrationBuilder.CreateIndex(
                name: "ix_certificate_credential_tenant_gateway_status",
                schema: "identity",
                table: "certificate_credential",
                columns: new[] { "tenant_id", "gateway_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ux_certificate_credential_tenant_der_sha256",
                schema: "identity",
                table: "certificate_credential",
                columns: new[] { "tenant_id", "der_sha256" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_certificate_credential_tenant_serial",
                schema: "identity",
                table: "certificate_credential",
                columns: new[] { "tenant_id", "serial_number" },
                unique: true);

            migrationBuilder.Sql(RlsPolicySql.GrantSchemaUsage("identity"));
            migrationBuilder.Sql(RlsPolicySql.EnableForTenantTable("identity", "certificate_credential"));
            migrationBuilder.Sql(
                "ALTER TABLE identity.certificate_credential " +
                "ADD CONSTRAINT fk_certificate_credential_gateway FOREIGN KEY (tenant_id, gateway_id) " +
                "REFERENCES gateways.gateway(tenant_id, id) ON DELETE RESTRICT;");
            migrationBuilder.Sql(
                "ALTER TABLE identity.certificate_credential " +
                "ADD CONSTRAINT fk_certificate_credential_supersedes FOREIGN KEY (tenant_id, supersedes_credential_id) " +
                "REFERENCES identity.certificate_credential(tenant_id, id) ON DELETE RESTRICT;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                "ALTER TABLE identity.certificate_credential DROP CONSTRAINT IF EXISTS fk_certificate_credential_supersedes;");
            migrationBuilder.Sql(
                "ALTER TABLE identity.certificate_credential DROP CONSTRAINT IF EXISTS fk_certificate_credential_gateway;");
            migrationBuilder.Sql(RlsPolicySql.DisableForTenantTable("identity", "certificate_credential"));
            migrationBuilder.DropTable(
                name: "certificate_credential",
                schema: "identity");
            migrationBuilder.Sql(RlsPolicySql.RevokeSchemaUsage("identity"));
        }
    }
}
