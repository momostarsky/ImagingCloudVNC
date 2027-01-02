-- CloudVNA local/CI PostgreSQL role bootstrap (M0-T03-S02).
-- Production deployments provision these roles via secret-managed DBA scripts;
-- passwords and cluster-level credentials must never be stored in this file.

DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'cvna_migrator') THEN
        CREATE ROLE cvna_migrator LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOBYPASSRLS;
    END IF;

    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'cvna_app') THEN
        CREATE ROLE cvna_app LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOBYPASSRLS;
    END IF;

    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'cvna_worker') THEN
        CREATE ROLE cvna_worker LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOBYPASSRLS;
    END IF;

    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'cvna_platform_ops') THEN
        CREATE ROLE cvna_platform_ops LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOBYPASSRLS;
    END IF;
END
$$;
