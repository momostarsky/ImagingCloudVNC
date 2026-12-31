#!/usr/bin/env bash
# SP0-C S01：按 version.lock.json 下载、校验并解包 OHIF 官方预构建静态产物（CVNA-M0-T09-S01）。
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
SPIKE_DIR="$(cd "${SCRIPT_DIR}/.." && pwd)"
LOCK_FILE="${SPIKE_DIR}/version.lock.json"
VENDOR_DIR="${SP0C_VENDOR_DIR:-${SPIKE_DIR}/vendor}"
CACHE_DIR="${SP0C_CACHE_DIR:-${VENDOR_DIR}}"

eval "$(python3 - "${LOCK_FILE}" <<'PY'
import json
import shlex
import sys

lock = json.load(open(sys.argv[1], encoding="utf-8"))
print(f"LOCK_VERSION={shlex.quote(str(lock['version']))}")
print(f"LOCK_TAG={shlex.quote(str(lock['gitTag']))}")
print(f"LOCK_COMMIT={shlex.quote(str(lock['gitCommit']))}")
print(f"LOCK_URL={shlex.quote(str(lock['tarballUrl']))}")
print(f"LOCK_SHA256={shlex.quote(str(lock['tarballSha256']))}")
print(f"LOCK_SHA1={shlex.quote(str(lock['tarballSha1']))}")
print(f"LOCK_INTEGRITY={shlex.quote(str(lock['npmIntegrity']))}")
print(f"LOCK_BYTES={shlex.quote(str(lock['tarballBytes']))}")
print(f"LOCK_DIST_FILES={shlex.quote(str(lock['distFileCount']))}")
PY
)"

TARBALL="${CACHE_DIR}/ohif-app-${LOCK_VERSION}.tgz"
mkdir -p "${CACHE_DIR}"

if [[ ! -f "${TARBALL}" || "${SP0C_FORCE_DOWNLOAD:-0}" == "1" ]]; then
  TMP_FILE="$(mktemp "${CACHE_DIR}/.ohif-download.XXXXXX")"
  trap 'rm -f "${TMP_FILE}"' EXIT
  DOWNLOAD_OK=0
  for ATTEMPT in 1 2 3 4 5; do
    if curl -fsSL --connect-timeout 20 --speed-limit 10240 --speed-time 20 -o "${TMP_FILE}" "${LOCK_URL}"; then
      DOWNLOAD_OK=1
      break
    fi
    echo "SP0C_OHIF_DOWNLOAD_RETRY attempt=${ATTEMPT} status=retry" >&2
    rm -f "${TMP_FILE}"
    sleep 2
  done
  if [[ "${DOWNLOAD_OK}" != "1" ]]; then
    echo "SP0C_OHIF_DOWNLOAD=FAIL url=${LOCK_URL}" >&2
    exit 1
  fi
  mv "${TMP_FILE}" "${TARBALL}"
  trap - EXIT
fi

ACTUAL_SHA256="$(sha256sum "${TARBALL}" | awk '{print $1}')"
ACTUAL_SHA1="$(sha1sum "${TARBALL}" | awk '{print $1}')"
ACTUAL_BYTES="$(stat -c '%s' "${TARBALL}")"
ACTUAL_INTEGRITY="sha512-$(openssl dgst -sha512 -binary "${TARBALL}" | base64 -w0)"

if [[ "${ACTUAL_SHA256}" != "${LOCK_SHA256}" ]]; then
  echo "SP0C_OHIF_TARBALL_SHA256_MISMATCH expected=${LOCK_SHA256} actual=${ACTUAL_SHA256}" >&2
  exit 1
fi
if [[ "${ACTUAL_SHA1}" != "${LOCK_SHA1}" ]]; then
  echo "SP0C_OHIF_TARBALL_SHA1_MISMATCH expected=${LOCK_SHA1} actual=${ACTUAL_SHA1}" >&2
  exit 1
fi
if [[ "${ACTUAL_BYTES}" != "${LOCK_BYTES}" ]]; then
  echo "SP0C_OHIF_TARBALL_BYTES_MISMATCH expected=${LOCK_BYTES} actual=${ACTUAL_BYTES}" >&2
  exit 1
fi
if [[ "${ACTUAL_INTEGRITY}" != "${LOCK_INTEGRITY}" ]]; then
  echo "SP0C_OHIF_TARBALL_INTEGRITY_MISMATCH expected=${LOCK_INTEGRITY} actual=${ACTUAL_INTEGRITY}" >&2
  exit 1
fi

python3 - "${TARBALL}" <<'PY'
import sys
import tarfile

tarball = sys.argv[1]
with tarfile.open(tarball, "r:gz") as tf:
    for member in tf.getmembers():
        name = member.name
        if not name.startswith("package/") or ".." in name.split("/") or name.startswith("/"):
            raise SystemExit(f"SP0C_OHIF_TARBALL_UNSAFE_ENTRY={name}")
print("SP0C_OHIF_TARBALL_ENTRY_SAFETY=PASS")
PY

VENDOR_TARGET="${VENDOR_DIR}/ohif-${LOCK_VERSION}"
rm -rf "${VENDOR_TARGET}"
mkdir -p "${VENDOR_TARGET}"
tar -xzf "${TARBALL}" -C "${VENDOR_TARGET}" --strip-components=1 package/dist package/package.json package/LICENSE

DIST_ACTUAL_FILES="$(find "${VENDOR_TARGET}/dist" -type f | wc -l | tr -d ' ')"
if [[ "${DIST_ACTUAL_FILES}" != "${LOCK_DIST_FILES}" ]]; then
  echo "SP0C_OHIF_DIST_FILE_COUNT_MISMATCH expected=${LOCK_DIST_FILES} actual=${DIST_ACTUAL_FILES}" >&2
  exit 1
fi

DIST_DIGEST="$(python3 - "${VENDOR_TARGET}/dist" <<'PY'
import hashlib
import pathlib
import sys

root = pathlib.Path(sys.argv[1])
rows = []
for path in sorted(p for p in root.rglob("*") if p.is_file()):
    rel = path.relative_to(root).as_posix()
    rows.append(f"{hashlib.sha256(path.read_bytes()).hexdigest()}  {rel}\n")
print(hashlib.sha256("".join(rows).encode("utf-8")).hexdigest())
PY
)"

LOCK_DIST_TREE_SHA256="$(python3 - "${LOCK_FILE}" <<'PY'
import json
import sys

print(json.load(open(sys.argv[1], encoding="utf-8"))["distTreeSha256"])
PY
)"
if [[ "${DIST_DIGEST}" != "${LOCK_DIST_TREE_SHA256}" ]]; then
  echo "SP0C_OHIF_DIST_TREE_SHA256_MISMATCH expected=${LOCK_DIST_TREE_SHA256} actual=${DIST_DIGEST}" >&2
  exit 1
fi

echo "SP0C_OHIF_PACKAGE=@ohif/app"
echo "SP0C_OHIF_VERSION=${LOCK_VERSION}"
echo "SP0C_OHIF_GIT_TAG=${LOCK_TAG}"
echo "SP0C_OHIF_GIT_COMMIT=${LOCK_COMMIT}"
echo "SP0C_OHIF_TARBALL_URL=${LOCK_URL}"
echo "SP0C_OHIF_TARBALL_BYTES=${ACTUAL_BYTES}"
echo "SP0C_OHIF_TARBALL_SHA256=${ACTUAL_SHA256}"
echo "SP0C_OHIF_TARBALL_SHA1=${ACTUAL_SHA1}"
echo "SP0C_OHIF_TARBALL_INTEGRITY_VERIFIED=PASS"
echo "SP0C_OHIF_DIST_FILES=${DIST_ACTUAL_FILES}"
echo "SP0C_OHIF_DIST_TREE_SHA256=${DIST_DIGEST}"
echo "SP0C_OHIF_TARBALL_VERIFIED=PASS"
