# Patch 07.1 - rollback also when `docker compose up` fails

`scripts/deploy.sh` rolled back only when the health check failed. If `docker compose up` itself failed (for example the database container was unhealthy), the script stopped and the previous version was not restored. Now both cases roll back.

Files: `scripts/deploy.sh`, `docs/deployment.md`.
