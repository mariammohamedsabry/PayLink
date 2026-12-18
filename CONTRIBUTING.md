# Contributing to PayLink

## Branches

- `main` is protected. Nobody pushes to it directly.
- Work on a short-lived branch for each change: `feature/<name>`, `fix/<name>` or `docs/<name>`.
- Link every branch to a GitHub issue.

## Pull requests

1. Open a pull request into `main`.
2. The CI workflow must be green.
3. Merge, then delete the branch.

## Checks before merging

Run these locally:

```bash
dotnet format PayLink.slnx          # fixes formatting
dotnet test PayLink.slnx            # all tests pass
docker compose up --build           # needs .env (copy .env.example); /health and /health/db answer on http://localhost:8080
```
