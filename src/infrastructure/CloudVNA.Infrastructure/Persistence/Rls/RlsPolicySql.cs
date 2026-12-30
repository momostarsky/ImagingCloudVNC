namespace CloudVNA.Infrastructure.Persistence.Rls;

internal static class RlsPolicySql
{
    private const string Roles = "cvna_app, cvna_worker";
    private const string Predicate =
        "tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid";

    public static string GrantSchemaUsage(string schema) =>
        $"""
        GRANT USAGE ON SCHEMA "{schema}" TO {Roles};
        """;

    public static string RevokeSchemaUsage(string schema) =>
        $"""
        REVOKE USAGE ON SCHEMA "{schema}" FROM {Roles};
        """;

    public static string EnableForTenantTable(string schema, string table) =>
        $"""
        ALTER TABLE "{schema}"."{table}" ENABLE ROW LEVEL SECURITY;
        ALTER TABLE "{schema}"."{table}" FORCE ROW LEVEL SECURITY;
        DROP POLICY IF EXISTS tenant_isolation_policy ON "{schema}"."{table}";
        CREATE POLICY tenant_isolation_policy ON "{schema}"."{table}"
            AS PERMISSIVE FOR ALL
            TO {Roles}
            USING ({Predicate})
            WITH CHECK ({Predicate});
        GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE "{schema}"."{table}" TO {Roles};
        """;

    public static string EnableAppendOnlyForTenantTable(string schema, string table) =>
        GrantSchemaUsage(schema)
        + EnableForTenantTable(schema, table)
        + $"""

        REVOKE ALL ON TABLE "{schema}"."{table}" FROM PUBLIC;
        REVOKE UPDATE, DELETE, TRUNCATE ON TABLE "{schema}"."{table}" FROM {Roles};
        """;

    public static string DisableForTenantTable(string schema, string table) =>
        $"""
        REVOKE SELECT, INSERT, UPDATE, DELETE ON TABLE "{schema}"."{table}" FROM {Roles};
        DROP POLICY IF EXISTS tenant_isolation_policy ON "{schema}"."{table}";
        ALTER TABLE "{schema}"."{table}" NO FORCE ROW LEVEL SECURITY;
        ALTER TABLE "{schema}"."{table}" DISABLE ROW LEVEL SECURITY;
        """;
}
