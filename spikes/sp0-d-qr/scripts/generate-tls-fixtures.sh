#!/usr/bin/env bash
# 生成 SP0-D Q/R over DICOM TLS 夹具：CA、服务端、已注册/未注册客户端、未受信任 rogue 客户端。
# 私钥仅生成于 .gitignore 的 spikes/*/.tls-fixtures/，禁止入库；同时生成运行时绑定与身份策略配置。
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
SPIKE_DIR="$(cd "${SCRIPT_DIR}/.." && pwd)"
SPEC="${SPIKE_DIR}/fixtures/tls-fixture.json"
OUT="${SPIKE_DIR}/.tls-fixtures"
FORCE=0

while [[ $# -gt 0 ]]; do
  case "$1" in
    --out)
      [[ $# -ge 2 ]] || { echo "usage: $0 [--out DIR] [--force]" >&2; exit 2; }
      OUT="$2"; shift 2 ;;
    --force) FORCE=1; shift ;;
    -h|--help) echo "Usage: $0 [--out DIR] [--force]"; exit 0 ;;
    *) echo "TLS_FIXTURE_ERROR unknown argument: $1" >&2; exit 2 ;;
  esac
done

for tool in openssl python3; do
  command -v "$tool" >/dev/null 2>&1 || { echo "TLS_FIXTURE_ERROR missing tool: $tool" >&2; exit 2; }
done
[[ -f "$SPEC" ]] || { echo "TLS_FIXTURE_ERROR missing spec: $SPEC" >&2; exit 2; }

mkdir -p "$OUT"
OUT="$(cd "$OUT" && pwd)"
TMP_DIR="$(mktemp -d "${TMPDIR:-/tmp}/cvna-sp0d-tls.XXXXXX")"
trap 'rm -rf "$TMP_DIR"' EXIT

mapfile -t CFG < <(python3 - "$SPEC" <<'PY'
import json, sys
spec = json.load(open(sys.argv[1], encoding="utf-8"))
if spec.get("schemaVersion") != 1:
    raise SystemExit("TLS_FIXTURE_ERROR unsupported schemaVersion")
if str(spec.get("key", {}).get("algorithm", "")).upper() != "RSA":
    raise SystemExit("TLS_FIXTURE_ERROR only RSA key algorithm is supported")
ca = spec["ca"]; server = spec["server"]; rogue_ca = spec["rogueCa"]; rogue_client = spec["rogueClient"]
digest = spec.get("digest", "sha256")
print(spec["key"]["bits"]); print(digest)
for label, item in [("ca", ca), ("server", server), ("rogueca", rogue_ca)]:
    print(f"{label}|{item['commonName']}|{item['organization']}|{item['serialHex']}|{item['days']}")
print("serversans|" + ",".join(server.get("sans", [])))
print("servereku|" + server["extendedKeyUsage"])
for c in spec["clients"]:
    print(f"client|{c['id']}|{c['commonName']}|{c['organization']}|{c['serialHex']}|{c['days']}|{c['extendedKeyUsage']}")
print(f"rogueclient|{rogue_client['commonName']}|{rogue_client['organization']}|{rogue_client['serialHex']}|{rogue_client['days']}|{rogue_client['extendedKeyUsage']}")
PY
)

KEY_BITS="${CFG[0]}"; DIGEST="${CFG[1]}"
IFS='|' read -r _ CA_CN CA_ORG CA_SERIAL CA_DAYS <<< "${CFG[2]}"
IFS='|' read -r _ SERVER_CN SERVER_ORG SERVER_SERIAL SERVER_DAYS <<< "${CFG[3]}"
IFS='|' read -r _ ROGUE_CA_CN ROGUE_CA_ORG ROGUE_CA_SERIAL ROGUE_CA_DAYS <<< "${CFG[4]}"
IFS='|' read -r _ SERVER_SANS <<< "${CFG[5]}"
IFS='|' read -r _ SERVER_EKU <<< "${CFG[6]}"
IFS='|' read -r _ CLIENT1_ID CLIENT1_CN CLIENT1_ORG CLIENT1_SERIAL CLIENT1_DAYS CLIENT1_EKU <<< "${CFG[7]}"
IFS='|' read -r _ CLIENT2_ID CLIENT2_CN CLIENT2_ORG CLIENT2_SERIAL CLIENT2_DAYS CLIENT2_EKU <<< "${CFG[8]}"
IFS='|' read -r _ ROGUE_CN ROGUE_ORG ROGUE_SERIAL ROGUE_DAYS ROGUE_EKU <<< "${CFG[9]}"

files_ready() {
  local name
  for name in ca.crt ca.key server.crt server.key registered-client.crt registered-client.key \
    unregistered-client.crt unregistered-client.key rogue-ca.crt rogue-ca.key rogue-client.crt rogue-client.key \
    bindings.json user-identity-policy.json fixture-manifest.json; do
    [[ -s "${OUT}/${name}" ]] || return 1
  done
}

if files_ready && [[ "$FORCE" -eq 0 ]]; then
  echo "TLS_FIXTURE_GENERATE mode=reuse dir=${OUT}"
else
  echo "TLS_FIXTURE_GENERATE mode=generate dir=${OUT}"
  rm -f "${OUT}"/*.crt "${OUT}"/*.key "${OUT}"/*.json

  gen_ca() {
    local key="$1" crt="$2" cn="$3" org="$4" serial="$5" days="$6"
    openssl genpkey -algorithm RSA -pkeyopt "rsa_keygen_bits:${KEY_BITS}" -out "$key" >/dev/null 2>&1
    chmod 600 "$key"
    openssl req -x509 -new -key "$key" "-${DIGEST}" -days "$days" -set_serial "0x${serial}" \
      -subj "/O=${org}/CN=${cn}" \
      -addext "basicConstraints=critical,CA:TRUE,pathlen:0" \
      -addext "keyUsage=critical,keyCertSign,cRLSign" \
      -addext "subjectKeyIdentifier=hash" -out "$crt" >/dev/null 2>&1
  }

  gen_leaf() {
    local key="$1" crt="$2" cn="$3" org="$4" serial="$5" days="$6" eku="$7" sans="${8:-}" ca_crt="$9" ca_key="${10}"
    openssl genpkey -algorithm RSA -pkeyopt "rsa_keygen_bits:${KEY_BITS}" -out "$key" >/dev/null 2>&1
    chmod 600 "$key"
    openssl req -new -key "$key" -subj "/O=${org}/CN=${cn}" -out "${TMP_DIR}/leaf.csr" >/dev/null 2>&1
    {
      echo "basicConstraints=critical,CA:FALSE"
      echo "keyUsage=critical,digitalSignature,keyEncipherment"
      echo "extendedKeyUsage=${eku}"
      [[ -n "$sans" ]] && echo "subjectAltName=${sans}"
      echo "subjectKeyIdentifier=hash"
      echo "authorityKeyIdentifier=keyid,issuer"
    } > "${TMP_DIR}/leaf.ext"
    openssl x509 -req -in "${TMP_DIR}/leaf.csr" -CA "$ca_crt" -CAkey "$ca_key" \
      -set_serial "0x${serial}" -days "$days" "-${DIGEST}" -extfile "${TMP_DIR}/leaf.ext" -out "$crt" >/dev/null 2>&1
  }

  gen_ca "${OUT}/ca.key" "${OUT}/ca.crt" "$CA_CN" "$CA_ORG" "$CA_SERIAL" "$CA_DAYS"
  gen_leaf "${OUT}/server.key" "${OUT}/server.crt" "$SERVER_CN" "$SERVER_ORG" "$SERVER_SERIAL" "$SERVER_DAYS" "$SERVER_EKU" "$SERVER_SANS" "${OUT}/ca.crt" "${OUT}/ca.key"
  gen_leaf "${OUT}/registered-client.key" "${OUT}/registered-client.crt" "$CLIENT1_CN" "$CLIENT1_ORG" "$CLIENT1_SERIAL" "$CLIENT1_DAYS" "$CLIENT1_EKU" "" "${OUT}/ca.crt" "${OUT}/ca.key"
  gen_leaf "${OUT}/unregistered-client.key" "${OUT}/unregistered-client.crt" "$CLIENT2_CN" "$CLIENT2_ORG" "$CLIENT2_SERIAL" "$CLIENT2_DAYS" "$CLIENT2_EKU" "" "${OUT}/ca.crt" "${OUT}/ca.key"
  gen_ca "${OUT}/rogue-ca.key" "${OUT}/rogue-ca.crt" "$ROGUE_CA_CN" "$ROGUE_CA_ORG" "$ROGUE_CA_SERIAL" "$ROGUE_CA_DAYS"
  gen_leaf "${OUT}/rogue-client.key" "${OUT}/rogue-client.crt" "$ROGUE_CN" "$ROGUE_ORG" "$ROGUE_SERIAL" "$ROGUE_DAYS" "$ROGUE_EKU" "" "${OUT}/rogue-ca.crt" "${OUT}/rogue-ca.key"
fi

openssl verify -CAfile "${OUT}/ca.crt" -purpose sslserver "${OUT}/server.crt" >/dev/null
openssl verify -CAfile "${OUT}/ca.crt" -purpose sslclient "${OUT}/registered-client.crt" >/dev/null
openssl verify -CAfile "${OUT}/ca.crt" -purpose sslclient "${OUT}/unregistered-client.crt" >/dev/null
if openssl verify -CAfile "${OUT}/ca.crt" -purpose sslclient "${OUT}/rogue-client.crt" >/dev/null 2>&1; then
  echo "TLS_FIXTURE_ERROR rogue client unexpectedly trusted by SP0-D CA" >&2
  exit 1
fi
for cert in ca server registered-client unregistered-client rogue-client; do
  openssl x509 -in "${OUT}/${cert}.crt" -noout -checkend 0 >/dev/null
done
echo "TLS_CERT_CHAIN=PASS ca=server=registered_client verified=true rogue_trusted=false"

# 生成绑定表、身份策略与清单（仅公钥指纹/元数据；策略文件含本地随机测试口令与 HMAC 密钥，禁止入库）
python3 - "$OUT" "$SPEC" <<'PY'
import datetime, hashlib, json, pathlib, os, secrets, sys
out = pathlib.Path(sys.argv[1]); spec = json.loads(pathlib.Path(sys.argv[2]).read_text(encoding="utf-8"))

def cert_fp(name):
    import subprocess
    text = subprocess.check_output(["openssl", "x509", "-in", str(out / f"{name}.crt"), "-noout", "-fingerprint", "-sha256"], text=True).strip()
    return text.split("=", 1)[1].replace(":", "").upper()

def cert_subject(name):
    import subprocess
    return subprocess.check_output(["openssl", "x509", "-in", str(out / f"{name}.crt"), "-noout", "-subject"], text=True).strip().replace("subject=", "")

registered_fp = cert_fp("registered-client")
unregistered_fp = cert_fp("unregistered-client")

bindings = {
  "schemaVersion": 1,
  "bindings": [
    {
      "principalId": "sp0d-doctor-01",
      "tenantId": "tenant-sp0d",
      "callingAe": "SP0D_SCU_01",
      "certSha256": registered_fp,
      "certSubject": cert_subject("registered-client"),
      "enabled": True
    }
  ]
}
(out / "bindings.json").write_text(json.dumps(bindings, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")

policy = {
  "schemaVersion": 1,
  "allowedIdentityTypes": ["UsernameAndPasscode", "Jwt"],
  "users": [{"username": "sp0d-doctor", "passcode": "Sp0D-" + secrets.token_hex(12)}],
  "jwt": {
    "issuer": "https://idp.sp0d.test",
    "audience": "CVNA_QR_SCP",
    "hmacKeyHex": os.urandom(32).hex(),
    "clockSkewSeconds": 30,
    "subject": "sp0d-jwt-doctor"
  },
  "allowDeviceCertOnly": True,
  "notes": "本地随机生成的 SP0-D 测试策略文件；仅用于模拟验证，非生产凭据，禁止入库。"
}
(out / "user-identity-policy.json").write_text(json.dumps(policy, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
os.chmod(out / "user-identity-policy.json", 0o600)

manifest = {
  "schemaVersion": 1,
  "generatedAtUtc": datetime.datetime.now(datetime.timezone.utc).replace(microsecond=0).isoformat().replace("+00:00", "Z"),
  "caSha256": cert_fp("ca"),
  "serverCertSha256": cert_fp("server"),
  "registeredClientCertSha256": registered_fp,
  "unregisteredClientCertSha256": unregistered_fp,
  "rogueClientCertSha256": cert_fp("rogue-client"),
  "registeredClientSubject": cert_subject("registered-client"),
  "unregisteredClientSubject": cert_subject("unregistered-client"),
  "bindingsFile": "bindings.json",
  "userIdentityPolicyFile": "user-identity-policy.json"
}
(out / "fixture-manifest.json").write_text(json.dumps(manifest, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
print(f"TLS_FIXTURE_MANIFEST registeredFp={registered_fp[:16]}... unregisteredFp={unregistered_fp[:16]}...")
PY
echo "TLS_FIXTURE_READY dir=${OUT}"
