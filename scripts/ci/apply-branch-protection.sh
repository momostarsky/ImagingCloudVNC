#!/usr/bin/env bash
set -euo pipefail

# Apply CloudVNA main branch protection from the committed declarative payload.
# Usage:
#   scripts/ci/apply-branch-protection.sh --dry-run
#   GITHUB_TOKEN=... scripts/ci/apply-branch-protection.sh --apply
# Token requires repository administration write permission. Never commit tokens.

REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
POLICY_FILE="${REPO_ROOT}/.github/branch-protection.main.json"
REPO="${CLOUDVNA_GITHUB_REPO:-momostarsky/ImagingCloudVNC}"
BRANCH="${CLOUDVNA_BRANCH:-main}"
MODE="${1:-}"

if [[ ! -f "${POLICY_FILE}" ]]; then
  echo "policy file not found: ${POLICY_FILE}" >&2
  exit 2
fi

python3 - <<'PY' "${POLICY_FILE}" >/dev/null
import json, sys
with open(sys.argv[1], encoding="utf-8") as handle:
    payload = json.load(handle)
assert isinstance(payload, dict), "policy must be a JSON object"
print("branch-protection policy JSON valid")
PY

ENDPOINT="https://api.github.com/repos/${REPO}/branches/${BRANCH}/protection"

case "${MODE}" in
  --dry-run)
    echo "dry-run: no remote changes will be made"
    echo "PUT ${ENDPOINT}"
    echo "payload: ${POLICY_FILE}"
    python3 - <<'PY' "${POLICY_FILE}"
import json, sys
with open(sys.argv[1], encoding="utf-8") as handle:
    payload = json.load(handle)
checks = payload.get("required_status_checks", {}).get("contexts", [])
print(f"required checks ({len(checks)}): {', '.join(checks)}")
print(f"strict={payload.get('required_status_checks', {}).get('strict')} enforce_admins={payload.get('enforce_admins')} linear_history={payload.get('required_linear_history')} force_push={payload.get('allow_force_pushes')} deletions={payload.get('allow_deletions')} reviews={payload.get('required_pull_request_reviews', {}).get('required_approving_review_count')}")
PY
    ;;
  --apply)
    if [[ -z "${GITHUB_TOKEN:-}" ]]; then
      echo "GITHUB_TOKEN is required for --apply; no remote changes made" >&2
      exit 3
    fi
    curl -fsS -X PUT \
      -H "Accept: application/vnd.github+json" \
      -H "Authorization: Bearer ${GITHUB_TOKEN}" \
      -H "X-GitHub-Api-Version: 2022-11-28" \
      --data-binary "@${POLICY_FILE}" \
      "${ENDPOINT}" >/dev/null
    echo "applied branch protection: ${REPO}@${BRANCH}"
    ;;
  *)
    echo "usage: $0 --dry-run | --apply" >&2
    exit 2
    ;;
esac
