# PayLink

PayLink is a bill-payment and digital-wallet backend (ASP.NET Core on .NET 10, SQL Server 2022, EF Core, a layered modular monolith). Customers pay electricity, water and mobile bills from a wallet. The billers (ElectroCo, AquaCo, TopUpNet) are mock servers included in this repository.

## Run it (two commands)

Requires Docker.

```bash
cp .env.example .env        # PowerShell: Copy-Item .env.example .env
docker compose up --build
```

- API and Swagger UI: http://localhost:8080/docs (OpenAPI JSON: http://localhost:8080/openapi/v1.json)
- Health: http://localhost:8080/health and http://localhost:8080/health/db
- Mock billers: http://localhost:5100 (make one fail on purpose with `POST /admin/{biller}/mode`)
- RabbitMQ management UI: http://localhost:15672 (user `paylink`, password from `.env`, default `paylink-dev`): see the queues, the messages and the dead-letter queue

## Test

```bash
dotnet test PayLink.slnx --settings coverage.runsettings --results-directory TestResults
python3 scripts/check-coverage.py TestResults 70     # domain line coverage, threshold 70%
```

## Pipeline and deployment

Every push builds, lints, tests, reports coverage and builds the Docker images. A push to `main` also deploys the stack locally, runs a health check and rolls back if it fails. Details, runner setup and manual rollback: [docs/deployment.md](docs/deployment.md). Comparison with two cloud options: [docs/deployment-comparison.md](docs/deployment-comparison.md).

## Layout

| Folder | Content |
|---|---|
| `src/PayLink.Domain` | entities, payment life cycle, fee strategies, money type |
| `src/PayLink.Application` | use cases, fraud rules, notification and reconciliation services, ports |
| `src/PayLink.Infrastructure` | SQL Server persistence and migrations, biller adapters |
| `src/PayLink.Api` | REST endpoints, outbox relay, status checks of Unknown payments |
| `src/PayLink.Worker` | worker service: consumes the events from RabbitMQ (notifications, reconciliation), delivers and retries messages |
| `src/PayLink.MockBillers` | the three mock billers |
| `tests/PayLink.Tests` | unit and application tests |
| `docs/` | requirements, design diagrams, architecture decision records (`docs/adr`), prompt log, deployment notes |
| `scripts/` | deploy, rollback, health check, coverage check |

Contributing rules: [CONTRIBUTING.md](CONTRIBUTING.md).
