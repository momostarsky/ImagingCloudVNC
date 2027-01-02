using System;
using CloudVNA.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CloudVNA.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddTenancyRbacRoles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "role",
                schema: "tenancy",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    display_name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    is_system = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_role", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_role_code", "\"code\" ~ '^[A-Za-z0-9_]{1,64}$'");
                    table.ForeignKey(
                        name: "fk_role_tenant",
                        column: x => x.tenant_id,
                        principalSchema: "tenancy",
                        principalTable: "tenant",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "role_permission",
                schema: "tenancy",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    role_id = table.Column<Guid>(type: "uuid", nullable: false),
                    permission_code = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_role_permission", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_role_permission_code", "\"permission_code\" ~ '^[A-Za-z0-9._-]{1,128}$'");
                    table.ForeignKey(
                        name: "fk_role_permission_role",
                        columns: x => new { x.tenant_id, x.role_id },
                        principalSchema: "tenancy",
                        principalTable: "role",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ux_role_tenant_code",
                schema: "tenancy",
                table: "role",
                columns: new[] { "tenant_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_role_permission_tenant_role_code",
                schema: "tenancy",
                table: "role_permission",
                columns: new[] { "tenant_id", "role_id", "permission_code" },
                unique: true);

            migrationBuilder.Sql(RlsPolicySql.EnableForTenantTable("tenancy", "role"));
            migrationBuilder.Sql(RlsPolicySql.EnableForTenantTable("tenancy", "role_permission"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(RlsPolicySql.DisableForTenantTable("tenancy", "role_permission"));
            migrationBuilder.Sql(RlsPolicySql.DisableForTenantTable("tenancy", "role"));
            migrationBuilder.DropTable(
                name: "role_permission",
                schema: "tenancy");

            migrationBuilder.DropTable(
                name: "role",
                schema: "tenancy");
        }
    }
}
