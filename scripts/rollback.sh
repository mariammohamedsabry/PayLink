#!/usr/bin/env bash
# Puts the previous application images back (the ones that were current before the last deploy).
# The database is not touched: see docs/deployment.md for what that means for migrations.
set -euo pipefail
cd "$(dirname "$0")/.."

IMAGES=(paylink-api paylink-worker paylink-mock-billers)
for img in "${IMAGES[@]}"; do
  docker image inspect "$img:previous" >/dev/null 2>&1 || {
    echo "No previous image for $img. Nothing to roll back to." >&2
    exit 1
  }
done

export PAYLINK_TAG=previous
docker compose up -d --no-build --remove-orphans

for img in "${IMAGES[@]}"; do
  docker tag "$img:previous" "$img:current"
done

bash scripts/healthcheck.sh 30 5
echo "Rolled back to the previous version"
