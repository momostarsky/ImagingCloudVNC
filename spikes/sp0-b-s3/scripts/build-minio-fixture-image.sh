#!/usr/bin/env bash
# 构建 SP0-B 隔离测试用 MinIO 容器镜像（官方二进制 + 本地 alpine 基础镜像）。
set -euo pipefail

IMAGE="${SP0B_MINIO_IMAGE:-cvna-sp0b-minio:release-2025-07-23t15-54-02z}"
EXPECTED_SHA="eef6581f6509f43ece007a6f2eb4c5e3ce41498c8956e919a7ac7b4b170fa431"
SOURCE_URL="https://dl.minio.org.cn/server/minio/release/linux-amd64/minio"

if docker image inspect "${IMAGE}" >/dev/null 2>&1; then
  echo "SP0B_MINIO_IMAGE=reuse image=${IMAGE} id=$(docker image inspect --format '{{.Id}}' "${IMAGE}")"
  echo "SP0B_MINIO_BINARY_SHA256=${EXPECTED_SHA} source=official-minio-release-mirror"
  exit 0
fi

WORK="$(mktemp -d)"
trap 'rm -rf "${WORK}"' EXIT

curl -fsSL --max-time 180 -o "${WORK}/minio" "${SOURCE_URL}"
ACTUAL_SHA="$(sha256sum "${WORK}/minio" | awk '{print $1}')"
if [[ "${ACTUAL_SHA}" != "${EXPECTED_SHA}" ]]; then
  echo "SP0B_MINIO_BINARY_SHA256=FAIL expected=${EXPECTED_SHA} actual=${ACTUAL_SHA}" >&2
  exit 1
fi
chmod 0755 "${WORK}/minio"
cat > "${WORK}/Dockerfile" <<'DOCKERFILE'
FROM alpine:3.22
COPY minio /usr/local/bin/minio
EXPOSE 9000 9001
ENTRYPOINT ["/usr/local/bin/minio"]
CMD ["server", "/data", "--address", ":9000", "--console-address", ":9001"]
DOCKERFILE
docker build -t "${IMAGE}" "${WORK}" >/dev/null
echo "SP0B_MINIO_IMAGE=built image=${IMAGE} id=$(docker image inspect --format '{{.Id}}' "${IMAGE}")"
echo "SP0B_MINIO_BINARY_SHA256=${EXPECTED_SHA} source=official-minio-release-mirror"
