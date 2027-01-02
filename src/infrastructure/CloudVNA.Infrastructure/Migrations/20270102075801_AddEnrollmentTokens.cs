using System;
using CloudVNA.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CloudVNA.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddEnrollmentTokens : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "enrollment_token",
                schema: "gateways",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    gateway_id = table.Column<Guid>(type: "uuid", nullable: false),
                    token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    purpose = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    consumed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    revoked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_enrollment_token", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_enrollment_token_expires", "\"expires_at\" > \"created_at\"");
                    table.CheckConstraint("ck_enrollment_token_hash", "\"token_hash\" ~ '^[0-9a-f]{64}$'");
                    table.CheckConstraint("ck_enrollment_token_purpose", "char_length(\"purpose\") BETWEEN 1 AND 32");
                    table.ForeignKey(
                        name: "fk_enrollment_token_gateway",
                        columns: x => new { x.tenant_id, x.gateway_id },
                        principalSchema: "gateways",
                        principalTable: "gateway",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_enrollment_token_tenant_gateway",
                schema: "gateways",
                table: "enrollment_token",
                columns: new[] { "tenant_id", "gateway_id" });

            migrationBuilder.CreateIndex(
                name: "ux_enrollment_token_tenant_hash",
                schema: "gateways",
                table: "enrollment_token",
                columns: new[] { "tenant_id", "token_hash" },
                unique: true);

            migrationBuilder.Sql(RlsPolicySql.EnableForTenantTable("gateways", "enrollment_token"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(RlsPolicySql.DisableForTenantTable("gateways", "enrollment_token"));
            migrationBuilder.DropTable(
                name: "enrollment_token",
                schema: "gateways");
        }
    }
}
