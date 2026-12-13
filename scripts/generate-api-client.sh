#!/usr/bin/env bash
set -euo pipefail

SWAGGER_URL="${ALERTHUB_SWAGGER_URL:-http://localhost:8080/swagger/v1/swagger.json}"
REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
GENERATED_DIR="$REPO_ROOT/frontend/AlertHub/src/app/core/api/generated"
TMP_DIR="$(mktemp -d)"
trap 'rm -rf "$TMP_DIR"' EXIT

curl -fsS "$SWAGGER_URL" -o "$TMP_DIR/alerthub-swagger.json"

GENERATED_PARENT="$(dirname "$GENERATED_DIR")"

# Remove the old output even if an earlier generator run created it as root.
docker run --rm -u 0:0 -v "$GENERATED_PARENT":/out alpine sh -c 'rm -rf /out/generated'
mkdir -p "$GENERATED_DIR"

docker run --rm -u "$(id -u):$(id -g)" \
  -v "$TMP_DIR":/input:ro \
  -v "$GENERATED_DIR":/output \
  openapitools/openapi-generator-cli:latest generate \
  -i /input/alerthub-swagger.json \
  -g typescript-angular \
  -o /output \
  --additional-properties=modelPropertyNaming=original
