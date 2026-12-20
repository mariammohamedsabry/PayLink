# Local deployment, health check and rollback

PayLink is deployed on one machine with `docker compose` (the API, the worker service, SQL Server, RabbitMQ and the mock billers). The pipeline does this on every push to `main`.

## How the pipeline deploys

`.github/workflows/ci.yml` has three jobs:

| Job | Runs on | What it does |
|---|---|---|
| `build-test` | every push | restore, format check (lint), build, all tests with coverage, fails if domain line coverage is below 70% |
| `docker-images` | every push, after `build-test` | checks the compose file and builds the three images (API, worker, mock billers) |
| `deploy` | push to `main` only, after both jobs above | runs `scripts/deploy.sh` on the self-hosted runner |

`scripts/deploy.sh`:

1. tags the images that run now as `:previous`;
2. builds the new images, tagged with the commit (first 12 characters), and marks them `:current`;
3. runs `docker compose up -d` (the API applies its migrations when it starts);
4. runs `scripts/healthcheck.sh`: `GET /health`, `GET /health/db` and a connection to the mock billers, 30 tries, 5 seconds apart;
5. if `docker compose up` itself fails, or the health check fails, it prints the log and runs `scripts/rollback.sh`, and the job is red.

## One-time setup of the runner

1. On the team laptop (Docker Desktop running), open the repository on GitHub: Settings > Actions > Runners > New self-hosted runner, and follow the steps for your operating system. On Windows the deploy step uses Git Bash (`shell: bash`), so install Git for Windows.
2. Settings > Secrets and variables > Actions > **Secrets**: add `MSSQL_SA_PASSWORD` (upper case, lower case and digits, 8+ characters).
3. Same page, **Variables**: add `DEPLOY_ENABLED` = `true`. Until this variable is set the deploy job is skipped, so a push does not wait for a runner that does not exist yet.

## Rollback

Automatic: the deploy script rolls back by itself when the stack does not start or the health check fails.

Manual, to return to the version before the last deploy:

```bash
bash scripts/rollback.sh
```

It starts the `:previous` images with `docker compose up -d --no-build` and runs the health check again. It needs at least two deployments to have something to go back to.

**What rollback does not do:** it does not undo database migrations. The data lives in the `db-data` volume and stays as it is. A migration that only adds tables or columns is safe, because the old version ignores them. If a migration ever removes or renames something, restore the database from a backup before rolling back. To wipe the database on purpose: `docker compose down -v`.

## Manual run without the pipeline

```bash
cp .env.example .env
docker compose up --build
bash scripts/healthcheck.sh
```
