#!/usr/bin/env bash
# Deploys the full stack on this machine with docker compose, checks health, and rolls back if the check fails.
# Usage: scripts/deploy.sh [tag]      (tag defaults to the git commit, first 12 characters)
# Needs a .env file next to docker-compose.yml (the pipeline writes it from a secret).
set -euo pipefail
cd "$(dirname "$0")/.."

TAG="${1:-${GITHUB_SHA:-$(git rev-parse HEAD 2>/dev/null || echo local)}}"
TAG="${TAG:0:12}"
IMAGES=(paylink-api paylink-worker paylink-mock-billers)

[ -f .env ] || { echo "Missing .env. Copy .env.example to .env first." >&2; exit 1; }

# 1. Remember what runs now, so rollback can return to it.
for img in "${IMAGES[@]}"; do
  if docker image inspect "$img:current" >/dev/null 2>&1; then
    docker tag "$img:current" "$img:previous"
  fi
done

# 2. Build the new images and mark them as the current ones.
export PAYLINK_TAG="$TAG"
docker compose build
for img in "${IMAGES[@]}"; do
  docker tag "$img:$TAG" "$img:current"
done

# 3. Start the new version (the API applies its database migrations on startup).
#    If compose cannot even start the stack, that is a failed deploy too: roll back.
if ! docker compose up -d --remove-orphans; then
  echo "docker compose up failed for $TAG. Rolling back." >&2
  docker compose logs --tail 60 || true
  bash scripts/rollback.sh || true
  exit 1
fi

# 4. Health check; roll back on failure.
if bash scripts/healthcheck.sh 30 5; then
  echo "Deployed $TAG"
  docker compose ps
else
  echo "Health check failed for $TAG. Rolling back." >&2
  docker compose logs --tail 60 api || true
  bash scripts/rollback.sh || true
  exit 1
fi
