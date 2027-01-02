using System;
using CloudVNA.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CloudVNA.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCertificateRecoveryRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "certificate_recovery_request",
                schema: "identity",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    gateway_id = table.Column<Guid>(type: "uuid", nullable: false),
                    credential_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    reason = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    requested_by = table.Column<Guid>(type: "uuid", nullable: false),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    approved_by = table.Column<Guid>(type: "uuid", nullable: true),
                    approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    issued_credential_id = table.Column<Guid>(type: "uuid", nullable: true),
                    decision_reason = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_certificate_recovery_request", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_certificate_recovery_request_reason", "char_length(btrim(\"reason\")) BETWEEN 1 AND 256");
                    table.CheckConstraint("ck_certificate_recovery_request_status", "\"status\" IN ('Pending','Approved','Rejected')");
                });

            migrationBuilder.CreateIndex(
                name: "ix_certificate_recovery_request_tenant_credential_status",
                schema: "identity",
                table: "certificate_recovery_request",
                columns: new[] { "tenant_id", "credential_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_certificate_recovery_request_tenant_gateway",
                schema: "identity",
                table: "certificate_recovery_request",
                columns: new[] { "tenant_id", "gateway_id" });

            migrationBuilder.Sql(RlsPolicySql.EnableForTenantTable("identity", "certificate_recovery_request"));
            migrationBuilder.Sql(
                "ALTER TABLE identity.certificate_recovery_request " +
                "ADD CONSTRAINT fk_certificate_recovery_request_gateway FOREIGN KEY (tenant_id, gateway_id) " +
                "REFERENCES gateways.gateway(tenant_id, id) ON DELETE RESTRICT;");
            migrationBuilder.Sql(
                "ALTER TABLE identity.certificate_recovery_request " +
                "ADD CONSTRAINT fk_certificate_recovery_request_credential FOREIGN KEY (tenant_id, credential_id) " +
                "REFERENCES identity.certificate_credential(tenant_id, id) ON DELETE RESTRICT;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                "ALTER TABLE identity.certificate_recovery_request DROP CONSTRAINT IF EXISTS fk_certificate_recovery_request_credential;");
            migrationBuilder.Sql(
                "ALTER TABLE identity.certificate_recovery_request DROP CONSTRAINT IF EXISTS fk_certificate_recovery_request_gateway;");
            migrationBuilder.Sql(RlsPolicySql.DisableForTenantTable("identity", "certificate_recovery_request"));
            migrationBuilder.DropTable(
                name: "certificate_recovery_request",
                schema: "identity");
        }
    }
}
