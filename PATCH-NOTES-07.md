# Patch 07 - CI/CD: coverage, images, local deploy, health check, rollback

## Files
New: `coverage.runsettings`, `.gitattributes`, `scripts/{check-coverage.py,deploy.sh,healthcheck.sh,rollback.sh}`, `docs/deployment.md`, `docs/deployment-comparison.md`
Changed: `.github/workflows/ci.yml`, `docker-compose.yml`, `tests/PayLink.Tests/PayLink.Tests.csproj` (adds `coverlet.collector`), `README.md`

## Apply
Copy the files to the same relative paths. Do not replace the whole repository.

## After applying (needed for the pipeline to deploy)
1. Register the self-hosted runner and add the `MSSQL_SA_PASSWORD` secret and the `DEPLOY_ENABLED=true` variable (see `docs/deployment.md`).
2. Run `dotnet format PayLink.slnx` once, then `dotnet test` locally, and push on a branch. The first green run shows the real coverage number; if it is under 70% the step fails on purpose.
