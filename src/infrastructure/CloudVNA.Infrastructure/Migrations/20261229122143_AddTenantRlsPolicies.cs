using CloudVNA.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CloudVNA.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddTenantRlsPolicies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(RlsPolicySql.GrantSchemaUsage("tenancy"));
            migrationBuilder.Sql(RlsPolicySql.EnableForTenantTable("tenancy", "membership"));
            migrationBuilder.Sql(RlsPolicySql.EnableForTenantTable("tenancy", "role_assignment"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(RlsPolicySql.DisableForTenantTable("tenancy", "role_assignment"));
            migrationBuilder.Sql(RlsPolicySql.DisableForTenantTable("tenancy", "membership"));
            migrationBuilder.Sql(RlsPolicySql.RevokeSchemaUsage("tenancy"));
        }
    }
}
