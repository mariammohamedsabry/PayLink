#!/usr/bin/env bash
# Waits until the stack answers. Exit 0 = healthy, 1 = still unhealthy after the retries.
# Usage: scripts/healthcheck.sh [tries] [seconds-between-tries]
set -u
TRIES="${1:-30}"
DELAY="${2:-5}"
API="http://localhost:${API_PORT:-8080}"
BILLERS="http://localhost:${BILLERS_PORT:-5100}"

for i in $(seq 1 "$TRIES"); do
  if curl -fsS "$API/health" >/dev/null 2>&1 \
     && curl -fsS "$API/health/db" >/dev/null 2>&1 \
     && curl -sS -o /dev/null --max-time 5 "$BILLERS/" 2>/dev/null; then
    echo "healthy: /health, /health/db and the mock billers answer (try $i)"
    exit 0
  fi
  echo "not healthy yet (try $i/$TRIES), waiting ${DELAY}s..."
  sleep "$DELAY"
done

echo "UNHEALTHY after $TRIES tries" >&2
exit 1
