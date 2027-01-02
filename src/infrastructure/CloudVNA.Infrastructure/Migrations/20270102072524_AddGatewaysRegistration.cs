using System;
using CloudVNA.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CloudVNA.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddGatewaysRegistration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "gateways");

            migrationBuilder.CreateTable(
                name: "gateway",
                schema: "gateways",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    registered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_gateway", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_gateway_name", "char_length(btrim(\"name\")) BETWEEN 1 AND 128");
                    table.CheckConstraint("ck_gateway_status", "\"status\" IN ('Active','Suspended')");
                });

            migrationBuilder.CreateTable(
                name: "calling_ae_binding",
                schema: "gateways",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    gateway_id = table.Column<Guid>(type: "uuid", nullable: false),
                    calling_ae_title = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    bound_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_calling_ae_binding", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_calling_ae_binding_title", "\"calling_ae_title\" ~ '^[A-Z0-9_ -]{1,16}$'");
                    table.ForeignKey(
                        name: "fk_calling_ae_binding_gateway",
                        columns: x => new { x.tenant_id, x.gateway_id },
                        principalSchema: "gateways",
                        principalTable: "gateway",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "gateway_callback_profile",
                schema: "gateways",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    gateway_id = table.Column<Guid>(type: "uuid", nullable: false),
                    callback_ae_title = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    host = table.Column<string>(type: "character varying(253)", maxLength: 253, nullable: false),
                    port = table.Column<int>(type: "integer", nullable: false),
                    tls_fingerprint_sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    max_concurrency = table.Column<int>(type: "integer", nullable: false),
                    registered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_gateway_callback_profile", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_gateway_callback_profile_concurrency", "\"max_concurrency\" BETWEEN 1 AND 1024");
                    table.CheckConstraint("ck_gateway_callback_profile_fingerprint", "\"tls_fingerprint_sha256\" ~ '^[0-9a-f]{64}$'");
                    table.CheckConstraint("ck_gateway_callback_profile_port", "\"port\" BETWEEN 1 AND 65535");
                    table.CheckConstraint("ck_gateway_callback_profile_title", "\"callback_ae_title\" ~ '^[A-Z0-9_ -]{1,16}$'");
                    table.ForeignKey(
                        name: "fk_gateway_callback_profile_gateway",
                        columns: x => new { x.tenant_id, x.gateway_id },
                        principalSchema: "gateways",
                        principalTable: "gateway",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_calling_ae_binding_tenant_gateway",
                schema: "gateways",
                table: "calling_ae_binding",
                columns: new[] { "tenant_id", "gateway_id" });

            migrationBuilder.CreateIndex(
                name: "ux_calling_ae_binding_tenant_title",
                schema: "gateways",
                table: "calling_ae_binding",
                columns: new[] { "tenant_id", "calling_ae_title" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_gateway_tenant_name",
                schema: "gateways",
                table: "gateway",
                columns: new[] { "tenant_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_gateway_callback_profile_tenant_gateway",
                schema: "gateways",
                table: "gateway_callback_profile",
                columns: new[] { "tenant_id", "gateway_id" },
                unique: true);

            migrationBuilder.Sql(RlsPolicySql.GrantSchemaUsage("gateways"));
            migrationBuilder.Sql(RlsPolicySql.EnableForTenantTable("gateways", "gateway"));
            migrationBuilder.Sql(RlsPolicySql.EnableForTenantTable("gateways", "calling_ae_binding"));
            migrationBuilder.Sql(RlsPolicySql.EnableForTenantTable("gateways", "gateway_callback_profile"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(RlsPolicySql.DisableForTenantTable("gateways", "gateway_callback_profile"));
            migrationBuilder.Sql(RlsPolicySql.DisableForTenantTable("gateways", "calling_ae_binding"));
            migrationBuilder.Sql(RlsPolicySql.DisableForTenantTable("gateways", "gateway"));
            migrationBuilder.DropTable(
                name: "calling_ae_binding",
                schema: "gateways");

            migrationBuilder.DropTable(
                name: "gateway_callback_profile",
                schema: "gateways");

            migrationBuilder.DropTable(
                name: "gateway",
                schema: "gateways");

            migrationBuilder.Sql(RlsPolicySql.RevokeSchemaUsage("gateways"));
        }
    }
}
