using System;
using CloudVNA.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CloudVNA.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddAuditLogAppendOnly : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "audit");

            migrationBuilder.CreateTable(
                name: "audit_log",
                schema: "audit",
                columns: table => new
                {
                    audit_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence_no = table.Column<long>(type: "bigint", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    principal_type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    principal_id = table.Column<Guid>(type: "uuid", nullable: true),
                    credential_fingerprint = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    action = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    target_type = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    target_id = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    outcome = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    reason_code = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    ip_hash = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    metadata = table.Column<string>(type: "json", nullable: false),
                    previous_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    entry_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_audit_log", x => x.audit_id);
                    table.CheckConstraint("ck_audit_log_hashes", "\"previous_hash\" ~ '^[0-9a-f]{64}$' AND \"entry_hash\" ~ '^[0-9a-f]{64}$'");
                    table.CheckConstraint("ck_audit_log_metadata_object", "json_typeof(\"metadata\") = 'object'");
                    table.CheckConstraint("ck_audit_log_outcome", "\"outcome\" IN ('Success', 'Denied', 'Failure')");
                    table.CheckConstraint("ck_audit_log_sequence_no", "\"sequence_no\" > 0");
                });

            migrationBuilder.CreateIndex(
                name: "ix_audit_log_principal_occurred_at",
                schema: "audit",
                table: "audit_log",
                columns: new[] { "tenant_id", "principal_type", "principal_id", "occurred_at" });

            migrationBuilder.CreateIndex(
                name: "ix_audit_log_tenant_action",
                schema: "audit",
                table: "audit_log",
                columns: new[] { "tenant_id", "action" });

            migrationBuilder.CreateIndex(
                name: "ix_audit_log_tenant_occurred_at",
                schema: "audit",
                table: "audit_log",
                columns: new[] { "tenant_id", "occurred_at" });

            migrationBuilder.CreateIndex(
                name: "ux_audit_log_tenant_sequence_no",
                schema: "audit",
                table: "audit_log",
                columns: new[] { "tenant_id", "sequence_no" },
                unique: true);

            migrationBuilder.Sql(RlsPolicySql.EnableAppendOnlyForTenantTable("audit", "audit_log") + """
                CREATE OR REPLACE FUNCTION audit.reject_audit_log_mutation() RETURNS trigger
                LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'audit.audit_log 是只追加表，禁止 % 操作', TG_OP USING ERRCODE = '42501';
                END;
                $$;
                CREATE TRIGGER trg_audit_log_no_update_delete
                    BEFORE UPDATE OR DELETE ON audit.audit_log
                    FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_audit_log_mutation();
                CREATE TRIGGER trg_audit_log_no_truncate
                    BEFORE TRUNCATE ON audit.audit_log
                    FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_audit_log_mutation();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER IF EXISTS trg_audit_log_no_update_delete ON audit.audit_log;
                DROP TRIGGER IF EXISTS trg_audit_log_no_truncate ON audit.audit_log;
                DROP FUNCTION IF EXISTS audit.reject_audit_log_mutation();
                """);
            migrationBuilder.Sql(RlsPolicySql.DisableForTenantTable("audit", "audit_log"));
            migrationBuilder.DropTable(
                name: "audit_log",
                schema: "audit");
            migrationBuilder.DropSchema(name: "audit");
        }
    }
}
