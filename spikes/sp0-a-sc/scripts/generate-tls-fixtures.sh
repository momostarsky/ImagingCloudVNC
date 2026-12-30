#!/usr/bin/env bash
# 生成并验证 SP0-A DICOM TLS 测试证书夹具（CA / SCP 服务端 / SCU 客户端，双向 TLS）。
# 私钥仅在输出目录本地生成，默认落入 .gitignore 的 spikes/*/.tls-fixtures/，禁止入库。
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
SPIKE_DIR="$(cd "${SCRIPT_DIR}/.." && pwd)"
SPEC="${SPIKE_DIR}/fixtures/tls-fixture.json"
OUT="${SPIKE_DIR}/.tls-fixtures"
FORCE=0
VERIFY_ONLY=0

usage() {
  echo "Usage: $0 [--out DIR] [--force] [--verify-only]" >&2
}

while [[ $# -gt 0 ]]; do
  case "$1" in
    --out)
      [[ $# -ge 2 ]] || { usage; exit 2; }
      OUT="$2"
      shift 2
      ;;
    --force)
      FORCE=1
      shift
      ;;
    --verify-only)
      VERIFY_ONLY=1
      shift
      ;;
    -h|--help)
      usage
      exit 0
      ;;
    *)
      echo "TLS_FIXTURE_ERROR unknown argument: $1" >&2
      usage
      exit 2
      ;;
  esac
done

for tool in openssl python3; do
  command -v "$tool" >/dev/null 2>&1 || { echo "TLS_FIXTURE_ERROR missing tool: $tool" >&2; exit 2; }
done

[[ -f "$SPEC" ]] || { echo "TLS_FIXTURE_ERROR missing spec: $SPEC" >&2; exit 2; }
mkdir -p "$OUT"
OUT="$(cd "$OUT" && pwd)"
TMP_DIR="$(mktemp -d "${TMPDIR:-/tmp}/cvna-sp0a-tls.XXXXXX")"
trap 'rm -rf "$TMP_DIR"' EXIT

IFS=$'\t' read -r KEY_ALG KEY_BITS DIGEST CA_CN CA_ORG CA_SERIAL CA_DAYS \
  SERVER_CN SERVER_ORG SERVER_SERIAL SERVER_DAYS SERVER_SANS SERVER_EKU \
  CLIENT_CN CLIENT_ORG CLIENT_SERIAL CLIENT_DAYS CLIENT_EKU < <(python3 - "$SPEC" <<'PY'
import json
import sys

spec = json.load(open(sys.argv[1], encoding="utf-8"))
if spec.get("schemaVersion") != 1:
    raise SystemExit("TLS_FIXTURE_ERROR unsupported schemaVersion")
key = spec["key"]
ca = spec["ca"]
server = spec["server"]
client = spec["client"]
if str(key.get("algorithm", "")).upper() != "RSA":
    raise SystemExit("TLS_FIXTURE_ERROR only RSA key algorithm is supported")
sans = ",".join(server.get("sans", []))
if not sans:
    raise SystemExit("TLS_FIXTURE_ERROR server.sans is required")
print("\t".join([
    "RSA",
    str(int(key["bits"])),
    spec.get("digest", "sha256"),
    ca["commonName"], ca["organization"], ca["serialHex"], str(int(ca["days"])),
    server["commonName"], server["organization"], server["serialHex"], str(int(server["days"])),
    sans, server["extendedKeyUsage"],
    client["commonName"], client["organization"], client["serialHex"], str(int(client["days"])),
    client["extendedKeyUsage"],
]))
PY
)

files_ready() {
  local name
  for name in ca.crt ca.key server.crt server.key client.crt client.key; do
    [[ -s "${OUT}/${name}" ]] || return 1
  done
  return 0
}

if [[ "$VERIFY_ONLY" -eq 1 ]]; then
  if ! files_ready; then
    echo "TLS_FIXTURE_ERROR missing fixture files in ${OUT}; run without --verify-only first" >&2
    exit 2
  fi
  echo "TLS_FIXTURE_GENERATE mode=verify-only dir=${OUT}"
elif files_ready && [[ "$FORCE" -eq 0 ]]; then
  echo "TLS_FIXTURE_GENERATE mode=reuse dir=${OUT} (use --force to regenerate)"
else
  echo "TLS_FIXTURE_GENERATE mode=generate dir=${OUT}"
  rm -f "${OUT}"/ca.crt "${OUT}"/ca.key "${OUT}"/server.crt "${OUT}"/server.key \
    "${OUT}"/client.crt "${OUT}"/client.key "${OUT}"/fixture-manifest.json

  openssl genpkey -algorithm "$KEY_ALG" -pkeyopt "rsa_keygen_bits:${KEY_BITS}" -out "${OUT}/ca.key" >/dev/null 2>&1
  openssl genpkey -algorithm "$KEY_ALG" -pkeyopt "rsa_keygen_bits:${KEY_BITS}" -out "${OUT}/server.key" >/dev/null 2>&1
  openssl genpkey -algorithm "$KEY_ALG" -pkeyopt "rsa_keygen_bits:${KEY_BITS}" -out "${OUT}/client.key" >/dev/null 2>&1
  chmod 600 "${OUT}/ca.key" "${OUT}/server.key" "${OUT}/client.key"

  openssl req -x509 -new -key "${OUT}/ca.key" "-${DIGEST}" -days "$CA_DAYS" \
    -set_serial "0x${CA_SERIAL}" -subj "/O=${CA_ORG}/CN=${CA_CN}" \
    -addext "basicConstraints=critical,CA:TRUE,pathlen:0" \
    -addext "keyUsage=critical,keyCertSign,cRLSign" \
    -addext "subjectKeyIdentifier=hash" \
    -out "${OUT}/ca.crt" >/dev/null 2>&1

  openssl req -new -key "${OUT}/server.key" -subj "/O=${SERVER_ORG}/CN=${SERVER_CN}" \
    -out "${TMP_DIR}/server.csr" >/dev/null 2>&1
  cat > "${TMP_DIR}/server.ext" <<EOF
basicConstraints=critical,CA:FALSE
keyUsage=critical,digitalSignature,keyEncipherment
extendedKeyUsage=${SERVER_EKU}
subjectAltName=${SERVER_SANS}
subjectKeyIdentifier=hash
authorityKeyIdentifier=keyid,issuer
EOF
  openssl x509 -req -in "${TMP_DIR}/server.csr" -CA "${OUT}/ca.crt" -CAkey "${OUT}/ca.key" \
    -set_serial "0x${SERVER_SERIAL}" -days "$SERVER_DAYS" "-${DIGEST}" \
    -extfile "${TMP_DIR}/server.ext" -out "${OUT}/server.crt" >/dev/null 2>&1

  openssl req -new -key "${OUT}/client.key" -subj "/O=${CLIENT_ORG}/CN=${CLIENT_CN}" \
    -out "${TMP_DIR}/client.csr" >/dev/null 2>&1
  cat > "${TMP_DIR}/client.ext" <<EOF
basicConstraints=critical,CA:FALSE
keyUsage=critical,digitalSignature,keyEncipherment
extendedKeyUsage=${CLIENT_EKU}
subjectKeyIdentifier=hash
authorityKeyIdentifier=keyid,issuer
EOF
  openssl x509 -req -in "${TMP_DIR}/client.csr" -CA "${OUT}/ca.crt" -CAkey "${OUT}/ca.key" \
    -set_serial "0x${CLIENT_SERIAL}" -days "$CLIENT_DAYS" "-${DIGEST}" \
    -extfile "${TMP_DIR}/client.ext" -out "${OUT}/client.crt" >/dev/null 2>&1
fi

# 证书链、用途、有效期与 EKU/SAN 断言
openssl verify -CAfile "${OUT}/ca.crt" -purpose sslserver "${OUT}/server.crt" >/dev/null
openssl verify -CAfile "${OUT}/ca.crt" -purpose sslclient "${OUT}/client.crt" >/dev/null
for cert in ca server client; do
  openssl x509 -in "${OUT}/${cert}.crt" -noout -checkend 0 >/dev/null
done
diff -q <(openssl x509 -in "${OUT}/ca.crt" -pubkey -noout) \
  <(openssl pkey -in "${OUT}/ca.key" -pubout) >/dev/null
diff -q <(openssl x509 -in "${OUT}/server.crt" -pubkey -noout) \
  <(openssl pkey -in "${OUT}/server.key" -pubout) >/dev/null
diff -q <(openssl x509 -in "${OUT}/client.crt" -pubkey -noout) \
  <(openssl pkey -in "${OUT}/client.key" -pubout) >/dev/null

CA_TEXT="$(openssl x509 -in "${OUT}/ca.crt" -noout -text)"
SERVER_TEXT="$(openssl x509 -in "${OUT}/server.crt" -noout -text)"
CLIENT_TEXT="$(openssl x509 -in "${OUT}/client.crt" -noout -text)"
grep -q "CA:TRUE" <<< "$CA_TEXT"
grep -q "TLS Web Server Authentication" <<< "$SERVER_TEXT"
grep -q "DNS:localhost" <<< "$SERVER_TEXT"
grep -q "DNS:sp0a-scp.local" <<< "$SERVER_TEXT"
grep -q "IP Address:127.0.0.1" <<< "$SERVER_TEXT"
grep -q "TLS Web Client Authentication" <<< "$CLIENT_TEXT"
echo "TLS_CERT_CHAIN=PASS ca=server=client verified=true key_match=true"

# 双向 TLS 握手与主机名校验；生成夹具清单（仅公钥指纹，不含私钥内容）
python3 - "${OUT}" "${SPEC}" <<'PY'
import datetime
import hashlib
import json
import pathlib
import socket
import ssl
import subprocess
import sys
import threading

out = pathlib.Path(sys.argv[1])
spec_path = pathlib.Path(sys.argv[2])
spec = json.loads(spec_path.read_text(encoding="utf-8"))


def x509_field(name: str, flag: str) -> str:
    return subprocess.check_output(
        ["openssl", "x509", "-in", str(out / f"{name}.crt"), "-noout", flag],
        text=True,
    ).strip()


server_ctx = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
server_ctx.minimum_version = ssl.TLSVersion.TLSv1_2
server_ctx.load_cert_chain(out / "server.crt", out / "server.key")
server_ctx.load_verify_locations(cafile=str(out / "ca.crt"))
server_ctx.verify_mode = ssl.CERT_REQUIRED

client_ctx = ssl.SSLContext(ssl.PROTOCOL_TLS_CLIENT)
client_ctx.minimum_version = ssl.TLSVersion.TLSv1_2
client_ctx.check_hostname = True
client_ctx.load_verify_locations(cafile=str(out / "ca.crt"))
client_ctx.load_cert_chain(out / "client.crt", out / "client.key")

result: dict[str, str] = {}
with socket.socket(socket.AF_INET, socket.SOCK_STREAM) as listener:
    listener.bind(("127.0.0.1", 0))
    listener.listen(1)
    listener.settimeout(5)
    port = listener.getsockname()[1]


    def serve() -> None:
        try:
            conn, _ = listener.accept()
            with server_ctx.wrap_socket(conn, server_side=True) as tls:
                result["server_version"] = tls.version()
                result["server_cipher"] = tls.cipher()[0]
                payload = tls.recv(64)
                tls.sendall(b"SP0A-TLS-OK:" + payload)
        except Exception as exc:  # noqa: BLE001 - 测试夹具脚本需报告握手失败
            result["server_error"] = repr(exc)


    thread = threading.Thread(target=serve, daemon=True)
    thread.start()
    with socket.create_connection(("127.0.0.1", port), timeout=5) as raw:
        with client_ctx.wrap_socket(raw, server_hostname="localhost") as tls:
            result["client_version"] = tls.version()
            result["client_cipher"] = tls.cipher()[0]
            tls.sendall(b"dicom-tls-fixture")
            reply = tls.recv(64)
    thread.join(timeout=5)

if "server_error" in result:
    raise SystemExit(f"TLS_MTLS_HANDSHAKE=FAIL server_error={result['server_error']}")
if reply != b"SP0A-TLS-OK:dicom-tls-fixture":
    raise SystemExit(f"TLS_MTLS_HANDSHAKE=FAIL reply={reply!r}")
if result["client_version"] != result["server_version"]:
    raise SystemExit(f"TLS_MTLS_HANDSHAKE=FAIL version mismatch {result}")
if result["server_version"] not in {"TLSv1.2", "TLSv1.3"}:
    raise SystemExit(f"TLS_MTLS_HANDSHAKE=FAIL unsupported version {result}")
print(
    f"TLS_MTLS_HANDSHAKE=PASS version={result['server_version']} "
    f"cipher={result['server_cipher']} hostname=localhost"
)


def cert_info(name: str, spec_section: dict) -> dict:
    pem = (out / f"{name}.crt").read_text(encoding="ascii")
    der = ssl.PEM_cert_to_DER_cert(pem)
    digest_hex = hashlib.sha256(der).hexdigest()
    fingerprint = ":".join(digest_hex[i : i + 2].upper() for i in range(0, len(digest_hex), 2))
    serial = x509_field(name, "-serial").split("=", 1)[1]
    if int(serial, 16) != int(str(spec_section["serialHex"]), 16):
        raise SystemExit(f"TLS_FIXTURE_MANIFEST=FAIL serial mismatch for {name}: {serial}")
    return {
        "file": f"{name}.crt",
        "sha256": digest_hex,
        "sha256Fingerprint": fingerprint,
        "serialHex": str(spec_section["serialHex"]),
        "subject": x509_field(name, "-subject"),
        "notAfter": x509_field(name, "-enddate").split("=", 1)[1],
    }


manifest = {
    "schemaVersion": 1,
    "fixtureSpec": "fixtures/tls-fixture.json",
    "generatedAtUtc": datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
    "mtls": {
        "result": "PASS",
        "tlsVersion": result["server_version"],
        "cipher": result["server_cipher"],
        "serverHostname": "localhost",
    },
    "certificates": {
        "ca": cert_info("ca", spec["ca"]),
        "server": cert_info("server", spec["server"]),
        "client": cert_info("client", spec["client"]),
    },
    "privateKeyPolicy": "generated locally in .tls-fixtures/ (gitignored); never committed",
}
(out / "fixture-manifest.json").write_text(
    json.dumps(manifest, ensure_ascii=False, indent=2, sort_keys=True) + "\n",
    encoding="utf-8",
)
print("TLS_FIXTURE_MANIFEST=" + json.dumps(manifest, ensure_ascii=False, sort_keys=True))
PY

echo "TLS_FIXTURES_VERIFIED=PASS dir=${OUT}"
