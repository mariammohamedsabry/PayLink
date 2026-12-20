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

## Load test

With the stack running (`docker compose up`), a smoke run first and then the full run (100 payments per second for 1 minute, standard library only, nothing to install):

```bash
python scripts/load-test.py --service-id 1 --accounts 10 --rate 5 --duration 10
python scripts/load-test.py --service-id 1
```

`--service-id` is the ElectroCo service id from `GET /billers`. `scripts/check-db.sql` checks the ledger afterwards (no negative balance, balanced journals). The measured results and what they mean are in [docs/architecture-analysis.md](docs/architecture-analysis.md).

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
| `docs/` | see the table below |
| `scripts/` | deploy, rollback, health check, coverage check, load test, ledger check (`check-db.sql`) |

Contributing rules: [CONTRIBUTING.md](CONTRIBUTING.md).

## Documentation

| Document | Content |
|---|---|
| [docs/requirements.md](docs/requirements.md) | requirements pack: user stories, non-functional requirements, design decisions (AD-01 to AD-24) |
| [docs/design/](docs/design) | PlantUML sources: use cases, domain classes, state diagram, sequence diagrams, ER diagram |
| [docs/design-patterns.md](docs/design-patterns.md) | the five design patterns: problem, code before, AI prompt and answer, critique, final code, and where each lives in the repository |
| [docs/adr/](docs/adr) | architecture decision records: 0001 architecture style, 0002 event-driven notifications and reconciliation, 0003 data ownership |
| [docs/architecture-analysis.md](docs/architecture-analysis.md) | performance, availability and modifiability of the chosen architecture, with the load test numbers |
| [docs/change-request-electroco-v2.md](docs/change-request-electroco-v2.md) | the ElectroCo v2 change: which files changed and which did not |
| [docs/deployment.md](docs/deployment.md), [docs/deployment-comparison.md](docs/deployment-comparison.md) | local deployment, health check, rollback; comparison with two cloud options |
| [docs/prompt-log.md](docs/prompt-log.md) | AI prompts and my verdicts |
