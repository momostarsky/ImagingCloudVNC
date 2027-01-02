using System;
using CloudVNA.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CloudVNA.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPlatformAccessTickets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "platform_access_ticket",
                schema: "tenancy",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    requested_by = table.Column<Guid>(type: "uuid", nullable: false),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    reason_code = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    permissions = table.Column<string[]>(type: "text[]", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    approved_by = table.Column<Guid>(type: "uuid", nullable: true),
                    approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    rejected_by = table.Column<Guid>(type: "uuid", nullable: true),
                    rejected_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    revoked_by = table.Column<Guid>(type: "uuid", nullable: true),
                    revoked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    decision_reason = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_platform_access_ticket", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_platform_access_ticket_no_self_approval", "\"approved_by\" IS NULL OR \"approved_by\" <> \"requested_by\"");
                    table.CheckConstraint("ck_platform_access_ticket_permissions", "cardinality(\"permissions\") > 0");
                    table.CheckConstraint("ck_platform_access_ticket_reason", "char_length(btrim(\"reason_code\")) BETWEEN 1 AND 128");
                    table.CheckConstraint("ck_platform_access_ticket_status", "\"status\" IN ('Pending','Approved','Rejected','Revoked','Expired')");
                });

            migrationBuilder.CreateIndex(
                name: "ix_platform_access_ticket_tenant_requester",
                schema: "tenancy",
                table: "platform_access_ticket",
                columns: new[] { "tenant_id", "requested_by" });

            migrationBuilder.CreateIndex(
                name: "ix_platform_access_ticket_tenant_status_expires",
                schema: "tenancy",
                table: "platform_access_ticket",
                columns: new[] { "tenant_id", "status", "expires_at" });

            migrationBuilder.Sql(
                "ALTER TABLE tenancy.platform_access_ticket " +
                "ADD CONSTRAINT fk_platform_access_ticket_tenant FOREIGN KEY (tenant_id) " +
                "REFERENCES tenancy.tenant(id) ON DELETE RESTRICT;");
            migrationBuilder.Sql(RlsPolicySql.EnableForTenantTable("tenancy", "platform_access_ticket"));
            migrationBuilder.Sql(RlsPolicySql.EnablePlatformOpsPolicy("tenancy", "platform_access_ticket"));
            migrationBuilder.Sql(RlsPolicySql.GrantPlatformOpsSchemaUsage("tenancy"));
            migrationBuilder.Sql(
                "GRANT SELECT, INSERT, UPDATE ON TABLE tenancy.platform_access_ticket TO cvna_platform_ops;");
            migrationBuilder.Sql(
                "REVOKE ALL ON TABLE tenancy.platform_access_ticket FROM PUBLIC;");

            // 平台运维独立角色仅额外获得证书凭证的最小读写权限与受控策略，不复用普通业务角色。
            migrationBuilder.Sql(RlsPolicySql.EnablePlatformOpsPolicy("identity", "certificate_credential"));
            migrationBuilder.Sql(RlsPolicySql.GrantPlatformOpsSchemaUsage("identity"));
            migrationBuilder.Sql(
                "GRANT SELECT, UPDATE ON TABLE identity.certificate_credential TO cvna_platform_ops;");
            migrationBuilder.Sql(
                "REVOKE ALL ON TABLE identity.certificate_credential FROM PUBLIC;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(RlsPolicySql.DisablePlatformOpsPolicy("identity", "certificate_credential"));
            migrationBuilder.Sql("REVOKE SELECT, UPDATE ON TABLE identity.certificate_credential FROM cvna_platform_ops;");
            migrationBuilder.Sql(RlsPolicySql.DisablePlatformOpsPolicy("tenancy", "platform_access_ticket"));
            migrationBuilder.Sql("REVOKE ALL ON TABLE tenancy.platform_access_ticket FROM cvna_platform_ops;");
            migrationBuilder.Sql(
                "ALTER TABLE tenancy.platform_access_ticket DROP CONSTRAINT IF EXISTS fk_platform_access_ticket_tenant;");
            migrationBuilder.Sql(RlsPolicySql.DisableForTenantTable("tenancy", "platform_access_ticket"));
            migrationBuilder.DropTable(
                name: "platform_access_ticket",
                schema: "tenancy");
        }
    }
}
