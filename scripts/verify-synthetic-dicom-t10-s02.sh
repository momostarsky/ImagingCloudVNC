#!/usr/bin/env bash
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
PROJECT="${ROOT_DIR}/tests/tools/CloudVNA.TestDataGenerator/CloudVNA.TestDataGenerator.csproj"
SAMPLES_DIR="${1:-${ROOT_DIR}/docs/verification/artifacts/m0/test-results/t10-s02-samples}"
SEED="20261231"
EXPECTED_SAMPLES=7

TMP_DIR="$(mktemp -d)"
cleanup() {
  rm -rf "${TMP_DIR}"
}
trap cleanup EXIT

rm -rf "${SAMPLES_DIR}"
mkdir -p "${SAMPLES_DIR}"

echo "# CVNA-M0-T10-S02 合成 DICOM 生成器自检"
echo "\$ dotnet run --project tests/tools/CloudVNA.TestDataGenerator -c Release -- --seed ${SEED} --output ${SAMPLES_DIR#"${ROOT_DIR}/"}"
RUN1_OUTPUT="$(dotnet run --project "${PROJECT}" -c Release -- --seed "${SEED}" --output "${SAMPLES_DIR}")"
printf '%s\n' "${RUN1_OUTPUT}"

grep -q '^SYNTHETIC_DICOM_GENERATOR=PASS$' <<<"${RUN1_OUTPUT}"
grep -q '^KNOWN_HASH_CHECK=PASS$' <<<"${RUN1_OUTPUT}"
grep -q "^SAMPLES=${EXPECTED_SAMPLES}$" <<<"${RUN1_OUTPUT}"
grep -q '^SYNTHETIC_DICOM_SELF_CHECK=PASS$' <<<"${RUN1_OUTPUT}"
if grep -q 'knownHashVerified=false' <<<"${RUN1_OUTPUT}"; then
  echo "KNOWN_HASH_VERIFY_ALL=FAIL" >&2
  exit 1
else
  echo "KNOWN_HASH_VERIFY_ALL=PASS"
fi
echo "GENERATOR_SELF_CHECK=PASS"

echo
echo "# 固定种子三次独立生成字节级复现"
for round in 2 3; do
  OUT_DIR="${TMP_DIR}/run${round}"
  echo "\$ dotnet run --project tests/tools/CloudVNA.TestDataGenerator -c Release --no-build -- --seed ${SEED} --output <tmp>/run${round}"
  dotnet run --project "${PROJECT}" -c Release --no-build -- --seed "${SEED}" --output "${OUT_DIR}" \
    | grep -E '^(SYNTHETIC_DICOM_GENERATOR|SEED|SAMPLES|KNOWN_HASH_CHECK|SYNTHETIC_DICOM_SELF_CHECK)='
done

diff -r "${SAMPLES_DIR}" "${TMP_DIR}/run2" >/dev/null
echo "REPRO_RUN1_VS_RUN2_ZERO_DIFF=PASS"
diff -r "${TMP_DIR}/run2" "${TMP_DIR}/run3" >/dev/null
echo "REPRO_RUN2_VS_RUN3_ZERO_DIFF=PASS"

echo
echo "# 种子敏感性"
OTHER_OUTPUT="$(dotnet run --project "${PROJECT}" -c Release --no-build -- --seed 20261232 --output "${TMP_DIR}/other-seed")"
grep -q '^KNOWN_HASH_CHECK=SKIPPED_NON_DEFAULT_SEED$' <<<"${OTHER_OUTPUT}"
if diff -r "${SAMPLES_DIR}" "${TMP_DIR}/other-seed" >/dev/null 2>&1; then
  echo "SEED_SENSITIVITY=FAIL" >&2
  exit 1
fi
echo "SEED_SENSITIVITY=PASS seed=20261232_bytes_differ_from_20261231"

echo
echo "# dcmdump 独立解析与 Tag 断言"
for file in "${SAMPLES_DIR}"/*.dcm; do
  name="$(basename "${file}")"
  dump_file="${TMP_DIR}/${name}.dump"
  dcmdump "${file}" >"${dump_file}"
  echo "DCMDUMP_PARSE file=${name} result=PASS"
  cat "${dump_file}"
done

assert_dump() {
  local name="$1"
  local pattern="$2"
  if ! grep -Fq -- "${pattern}" "${TMP_DIR}/${name}.dump"; then
    echo "DCMDUMP_ASSERT=FAIL file=${name} pattern=${pattern}" >&2
    exit 1
  fi
}

assert_dump_not() {
  local name="$1"
  local pattern="$2"
  if grep -Fq -- "${pattern}" "${TMP_DIR}/${name}.dump"; then
    echo "DCMDUMP_ASSERT=FAIL file=${name} unexpected=${pattern}" >&2
    exit 1
  fi
}

for file in "${SAMPLES_DIR}"/*.dcm; do
  name="$(basename "${file}")"
  assert_dump "${name}" '(0010,0010) PN [SYNTHETIC_PATIENT_XYZ^D_'
  assert_dump "${name}" '(7fe0,0010) OW '
done

assert_dump 'ct-single-frame.dcm' '(0008,0060) CS [CT]'
assert_dump 'ct-single-frame.dcm' '(0012,0030) SH [NO]'
assert_dump 'ct-single-frame.dcm' '(0028,0301) CS [NO]'

assert_dump 'ct-multiframe.dcm' '(0008,0060) CS [CT]'
assert_dump 'ct-multiframe.dcm' '(0028,0008) IS [4]'
assert_dump 'ct-multiframe.dcm' '(5200,9230) SQ '

assert_dump 'mr-multiframe.dcm' '(0008,0060) CS [MR]'
assert_dump 'mr-multiframe.dcm' '(0028,0008) IS [3]'
assert_dump 'mr-multiframe.dcm' '(5200,9230) SQ '

assert_dump 'private-tag-nested.dcm' '(0011,0010) LO [CLOUDVNA_S02_TEST]'
assert_dump 'private-tag-nested.dcm' '(0011,1001) LO [SYNTHETIC_PHI_MARKER_S02_PRIVATE]'
assert_dump 'private-tag-nested.dcm' '(0013,0010) LO [CLOUDVNA_S02_NESTED]'
assert_dump 'private-tag-nested.dcm' '(0013,1001) LO [SYNTHETIC_PHI_MARKER_NESTED_S02]'
assert_dump 'private-tag-nested.dcm' '(0040,0275) SQ '

assert_dump 'burned-in-yes.dcm' '(0008,0060) CS [CR]'
assert_dump 'burned-in-yes.dcm' '(0012,0030) SH [YES]'
assert_dump 'burned-in-yes.dcm' '(0028,0301) CS [YES]'
assert_dump 'burned-in-yes.dcm' '(0020,4000) LT [SYNTHETIC_BURNED_IN_TEXT_S02]'

assert_dump 'burned-in-no.dcm' '(0012,0030) SH [NO]'
assert_dump 'burned-in-no.dcm' '(0028,0301) CS [NO]'

assert_dump 'burned-in-missing.dcm' '(0008,0060) CS [CR]'
assert_dump_not 'burned-in-missing.dcm' '(0012,0030)'
assert_dump_not 'burned-in-missing.dcm' '(0028,0301)'

for file in "${SAMPLES_DIR}"/*.dcm; do
  name="$(basename "${file}")"
  sha256="$(sha256sum "${file}" | awk '{print $1}')"
  echo "SAMPLE_SHA256 file=${name} sha256=${sha256}"
done

manifest_sha="$(sha256sum "${SAMPLES_DIR}/index.json" | awk '{print $1}')"
echo "MANIFEST_SHA256 file=index.json sha256=${manifest_sha}"
echo "TC_T10_S02_VERIFICATION=PASS samples=${EXPECTED_SAMPLES} seeds=20261231 dcmdump=PASS reproducible=PASS known_hashes=PASS"
