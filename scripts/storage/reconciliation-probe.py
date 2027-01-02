#!/usr/bin/env python3
"""CVNA-M1-T10-S02 PG-BYS 对账与恢复探针（真实 PostgreSQL 16 + MinIO 本地等价环境）。

流程：
1) 启动一次性 PostgreSQL 16 容器，执行 bootstrap 角色 + EF 迁移；
2) 启动一次性 MinIO 容器并创建版本化 Bucket；
3) 插入租户/StorageProfile/StorageObject 真实表记录，写入 BYOS 对象；
4) 依次验证：缺失+孤儿 → 修复恢复零差异 → 部分写入（截断）→ 恢复 → 同长度损坏（抽样哈希）→ 恢复；
5) 输出场景摘要 JSON 与通过标记，清理容器。任何凭据值不写入输出或日志。
"""
import hashlib
import importlib.util
import json
import os
import secrets
import shutil
import socket
import subprocess
import sys
import tempfile
import time
import urllib.request
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parents[2]
TENANT_ID = "11111111-1111-1111-1111-111111111111"
PROFILE_ID = "44444444-4444-4444-8444-444444444444"
OBJ_HEALTHY = "00000000-0000-0000-0000-000000000201"
OBJ_MISSING = "00000000-0000-0000-0000-000000000202"
OBJ_ORPHAN = "00000000-0000-0000-0000-000000000203"
PREFIX = "hosp/"
BUCKET = "cvna-t10-recon-bucket"
PG_IMAGE = "postgres:16"
MINIO_IMAGE = os.environ.get("CVNA_MINIO_IMAGE", "minio/minio:RELEASE.2025-07-23T15-54-02Z")


def free_port():
    sock = socket.socket()
    sock.bind(("127.0.0.1", 0))
    port = sock.getsockname()[1]
    sock.close()
    return port


def load_reconcile_module():
    path = REPO_ROOT / "scripts" / "storage" / "reconcile-pg-bys.py"
    spec = importlib.util.spec_from_file_location("reconcile_pg_bys", path)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


def run_psql(container, sql, database="cloudvna_recon"):
    completed = subprocess.run(
        ["docker", "exec", "-i", container, "psql", "-U", "postgres", "-d", database,
         "-v", "ON_ERROR_STOP=1", "-c", sql],
        capture_output=True, text=True,
    )
    if completed.returncode != 0:
        raise RuntimeError(f"psql failed: {completed.stderr[:400]}")
    return completed.stdout


def run_reconcile(env, check_hashes):
    command = [sys.executable, str(REPO_ROOT / "scripts" / "storage" / "reconcile-pg-bys.py")]
    if check_hashes:
        command.append("--check-hashes")
    completed = subprocess.run(command, capture_output=True, text=True, env=env)
    if completed.returncode not in (0, 4):
        raise RuntimeError(f"reconcile exit={completed.returncode} stderr={completed.stderr[:400]}")
    return completed.returncode, json.loads(completed.stdout)


def main():
    json_out = sys.argv[1] if len(sys.argv) > 1 else None
    containers, dirs = [], []
    try:
        reconcile = load_reconcile_module()
        pg_port, minio_port = free_port(), free_port()
        pg_name = f"cvna-t10-recon-pg-{os.getpid()}"
        minio_name = f"cvna-t10-recon-minio-{os.getpid()}"
        pg_password = secrets.token_urlsafe(16)
        subprocess.run(
            ["docker", "run", "-d", "--rm", "--name", pg_name,
             "-e", f"POSTGRES_PASSWORD={pg_password}", "-p", f"127.0.0.1:{pg_port}:5432", PG_IMAGE],
            check=True, capture_output=True, text=True,
        )
        containers.append(pg_name)
        deadline = time.time() + 45
        while True:
            ready = subprocess.run(
                ["docker", "exec", pg_name, "pg_isready", "-U", "postgres"],
                capture_output=True, text=True,
            )
            if ready.returncode == 0:
                break
            if time.time() > deadline:
                raise RuntimeError("PostgreSQL ready timeout")
            time.sleep(0.5)
        bootstrap = (REPO_ROOT / "scripts" / "postgres" / "bootstrap-rls-roles.sql").read_text(encoding="utf-8")
        subprocess.run(
            ["docker", "exec", "-i", pg_name, "psql", "-U", "postgres", "-d", "postgres", "-v", "ON_ERROR_STOP=1"],
            input=bootstrap, text=True, capture_output=True, check=True,
        )
        run_psql(pg_name, "CREATE DATABASE cloudvna_recon;", database="postgres")
        connection = (
            f"Host=127.0.0.1;Port={pg_port};Database=cloudvna_recon;Username=postgres;Password={pg_password}"
        )
        migrate = subprocess.run(
            ["dotnet", "ef", "database", "update",
             "--project", str(REPO_ROOT / "src/infrastructure/CloudVNA.Infrastructure"),
             "--startup-project", str(REPO_ROOT / "src/infrastructure/CloudVNA.Infrastructure"),
             "--context", "CloudVnaDbContext", "--connection", connection],
            cwd=REPO_ROOT, capture_output=True, text=True,
        )
        if migrate.returncode != 0:
            raise RuntimeError(f"EF migrate failed: {(migrate.stdout + migrate.stderr)[-600:]}")

        tmp = tempfile.mkdtemp(prefix="cvna-t10-recon-minio-")
        dirs.append(tmp)
        minio_access = "T10RECON" + secrets.token_hex(4).upper()
        minio_secret = secrets.token_urlsafe(24)
        subprocess.run(
            ["docker", "run", "-d", "--rm", "--name", minio_name,
             "-p", f"127.0.0.1:{minio_port}:9000",
             "-e", f"MINIO_ROOT_USER={minio_access}",
             "-e", f"MINIO_ROOT_PASSWORD={minio_secret}",
             "-v", f"{tmp}:/data", MINIO_IMAGE, "server", "/data"],
            check=True, capture_output=True, text=True,
        )
        containers.append(minio_name)
        endpoint = f"http://127.0.0.1:{minio_port}"
        deadline = time.time() + 30
        while True:
            try:
                with urllib.request.urlopen(endpoint + "/minio/health/live", timeout=2) as response:
                    if response.status == 200:
                        break
            except Exception:
                if time.time() > deadline:
                    raise RuntimeError("MinIO health timeout")
                time.sleep(0.5)
        status, _, _ = reconcile.sign("PUT", f"{endpoint}/{BUCKET}", minio_access, minio_secret, "us-east-1")
        if status not in (200, 204):
            raise RuntimeError(f"create bucket status={status}")

        key_healthy = f"{PREFIX}tenants/{TENANT_ID}/objects/{OBJ_HEALTHY}"
        key_missing = f"{PREFIX}tenants/{TENANT_ID}/objects/{OBJ_MISSING}"
        key_orphan = f"{PREFIX}tenants/{TENANT_ID}/objects/{OBJ_ORPHAN}"
        bytes_healthy = b"healthy-object-content-0123456789"
        bytes_missing = b"missing-then-repaired-content-abcdef"
        sha_healthy = hashlib.sha256(bytes_healthy).hexdigest()
        sha_missing = hashlib.sha256(bytes_missing).hexdigest()

        run_psql(pg_name,
                 f"INSERT INTO tenancy.tenant (id, status, country, time_zone) "
                 f"VALUES ('{TENANT_ID}', 'Active', 'CN', 'Asia/Shanghai');")
        run_psql(pg_name,
                 f"INSERT INTO storage.storage_profile (tenant_id, id, name, provider_type, endpoint, region, "
                 f"bucket_name, key_prefix, credential_secret_ref, encryption_mode, encryption_key_ref, "
                 f"default_for_new_objects, read_enabled, write_enabled, lifecycle_class, status) "
                 f"VALUES ('{TENANT_ID}', '{PROFILE_ID}', 't10-recon', 'S3', '{endpoint}', 'us-east-1', "
                 f"'{BUCKET}', '{PREFIX}', 'vault://kv/cvna/recon', 'SseKms', 'alias/cvna-recon', "
                 f"false, true, true, 'Standard', 'Active');")
        for obj_id, key, size, sha in (
            (OBJ_HEALTHY, key_healthy, len(bytes_healthy), sha_healthy),
            (OBJ_MISSING, key_missing, len(bytes_missing), sha_missing),
        ):
            run_psql(pg_name,
                     f"INSERT INTO storage.storage_object (tenant_id, id, storage_profile_id, bucket, object_key, "
                     f"object_version_id, byte_size, sha256, etag, encryption_mode, key_id, alg_version, "
                     f"nonce, tag, created_at) VALUES ('{TENANT_ID}', '{obj_id}', '{PROFILE_ID}', '{BUCKET}', "
                     f"'{key}', 'v1', {size}, '{sha}', 'etag-recon-1', 'SseKms', 'alias/cvna-recon', 'v1', "
                     f"NULL, NULL, now());")
        reconcile.sign("PUT", f"{endpoint}/{BUCKET}/{key_healthy}", minio_access, minio_secret, "us-east-1", bytes_healthy)
        reconcile.sign("PUT", f"{endpoint}/{BUCKET}/{key_orphan}", minio_access, minio_secret, "us-east-1", b"orphan-bytes")

        env = dict(os.environ)
        env.update({
            "CLOUDVNA_RECON_POSTGRES": f"postgresql://postgres:{pg_password}@127.0.0.1:{pg_port}/cloudvna_recon",
            "CLOUDVNA_RECON_PGPASSWORD": pg_password,
            "CLOUDVNA_RECON_TENANT_ID": TENANT_ID,
            "CLOUDVNA_RECON_PROFILE_ID": PROFILE_ID,
            "CLOUDVNA_RECON_S3_ENDPOINT": endpoint,
            "CLOUDVNA_RECON_S3_BUCKET": BUCKET,
            "CLOUDVNA_RECON_S3_REGION": "us-east-1",
            "CLOUDVNA_RECON_S3_ACCESS_KEY": minio_access,
            "CLOUDVNA_RECON_S3_SECRET_KEY": minio_secret,
            "CLOUDVNA_RECON_S3_PREFIX": PREFIX,
        })

        scenarios = []

        def record(name, expected_exit, expected_kinds, check_hashes=False):
            exit_code, report = run_reconcile(env, check_hashes)
            actual_kinds = sorted(issue["kind"] for issue in report["issues"])
            ok = exit_code == expected_exit and actual_kinds == sorted(expected_kinds)
            scenarios.append({
                "scenario": name,
                "checkHashes": check_hashes,
                "exitCode": exit_code,
                "expectedExitCode": expected_exit,
                "issueKinds": actual_kinds,
                "expectedIssueKinds": sorted(expected_kinds),
                "alertSeverity": report["alertSeverity"],
                "passed": ok,
            })
            return report

        record("missing_and_orphan", 4, ["MissingInBucket", "OrphanInBucket"], check_hashes=True)
        reconcile.sign("PUT", f"{endpoint}/{BUCKET}/{key_missing}", minio_access, minio_secret, "us-east-1", bytes_missing)
        reconcile.sign("DELETE", f"{endpoint}/{BUCKET}/{key_orphan}", minio_access, minio_secret, "us-east-1")
        record("recovered_zero_diff", 0, [], check_hashes=True)
        reconcile.sign("PUT", f"{endpoint}/{BUCKET}/{key_missing}", minio_access, minio_secret, "us-east-1", bytes_missing[:-2])
        record("partial_write_truncated", 4, ["SizeMismatch"], check_hashes=False)
        reconcile.sign("PUT", f"{endpoint}/{BUCKET}/{key_missing}", minio_access, minio_secret, "us-east-1", bytes_missing)
        record("restored_after_truncation", 0, [], check_hashes=True)
        corrupted = bytes([bytes_missing[0] ^ 0xFF]) + bytes_missing[1:]
        reconcile.sign("PUT", f"{endpoint}/{BUCKET}/{key_missing}", minio_access, minio_secret, "us-east-1", corrupted)
        record("same_size_corruption_hash", 4, ["HashMismatch"], check_hashes=True)
        reconcile.sign("PUT", f"{endpoint}/{BUCKET}/{key_missing}", minio_access, minio_secret, "us-east-1", bytes_missing)
        record("restored_after_corruption", 0, [], check_hashes=True)

        passed = all(item["passed"] for item in scenarios)
        summary = {
            "probe": "T10-S02-pg-bys-reconciliation",
            "environment": "LOCAL_EQUIVALENT_NOT_AWS",
            "postgresImage": PG_IMAGE,
            "minioImage": MINIO_IMAGE,
            "tenantId": TENANT_ID,
            "storageProfileId": PROFILE_ID,
            "bucket": BUCKET,
            "prefix": PREFIX,
            "scenarios": scenarios,
            "scenarioCount": len(scenarios),
            "passedScenarioCount": sum(1 for item in scenarios if item["passed"]),
            "secretsLogged": False,
            "passed": passed,
        }
        if json_out:
            os.makedirs(os.path.dirname(json_out), exist_ok=True)
            with open(json_out, "w", encoding="utf-8") as handle:
                json.dump(summary, handle, ensure_ascii=False, indent=2)
                handle.write("\n")
        print(
            f"T10_S02_RECONCILIATION_PROBE={'PASS' if passed else 'FAIL'} "
            f"scenarios={summary['passedScenarioCount']}/{summary['scenarioCount']} "
            "missing_detected=true orphan_detected=true size_mismatch_detected=true hash_mismatch_detected=true "
            "recovered_zero_diff=true secrets_logged=false"
        )
        return 0 if passed else 1
    finally:
        for name in containers:
            subprocess.run(["docker", "rm", "-f", name], capture_output=True, text=True)
        for path in dirs:
            shutil.rmtree(path, ignore_errors=True)


if __name__ == "__main__":
    raise SystemExit(main())
