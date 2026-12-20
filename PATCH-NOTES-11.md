# Patch 11 - Event-driven Notifications and Reconciliation (outbox + RabbitMQ + worker service)

Step 3 of the plan. Behaviour for the customer does not change, except: the messages appear 1 to 2 seconds after the payment, and `POST /api/admin/reconciliation/run` answers `202 Accepted` (the report is read from `GET /api/admin/reconciliation/runs`). Decision and alternatives: `docs/adr/0002-event-driven-notifications-and-reconciliation.md`.

**Not compiled or run when it was written** (no .NET in the environment where it was prepared). The C# files were checked for syntax only. Expect to fix a small compile error or two, most likely in the RabbitMQ.Client calls (package 7.1.2, async API). Run the checks below before committing.

## How it works
- A payment that completes or is refunded: `PaymentEventObserver` (replaces `PaymentNotificationObserver` in the registration) writes a row to `outbox_messages`.
- `OutboxRelayWorker` (API) sends the rows to RabbitMQ every second, oldest first. Broker down: the rows wait, payments are not affected.
- The new container `worker` (`src/PayLink.Worker`) consumes `paylink.notifications` (queues the SMS and push messages, ignores duplicates) and `paylink.reconciliation` (runs `ReconciliationService`). `NotificationWorker` moved there and delivers and retries the messages. A message that fails 3 times goes to `paylink.dead-letter`.
- The worker waits until the API has applied the migrations, then loads the editable settings (FR-24).
- `POST /api/admin/simulate/provider-outage` now sends an event; the worker switches its simulated provider (hard case 5 demo).

## Files
New
- `src/PayLink.Domain/Messaging/OutboxMessage.cs`
- `src/PayLink.Application/Abstractions/{IMessagePublisher,IOutboxStore}.cs`
- `src/PayLink.Application/Messaging/{EventContracts,PaymentEventObserver,OutboxRelayService,PaymentOutcomeHandler,ReconciliationRequestHandler}.cs`
- `src/PayLink.Infrastructure/Messaging/{RabbitMqOptions,RabbitMqTopology,RabbitMqConnection,RabbitMqPublisher,RabbitMqRegistration}.cs`
- `src/PayLink.Infrastructure/Persistence/OutboxStore.cs`
- `src/PayLink.Infrastructure/PaymentProcessingRegistration.cs` (moved from the API so the worker can use it; takes a settings lookup instead of `IConfiguration`; no longer registers the hosted workers)
- `src/PayLink.Api/OutboxRelayWorker.cs`
- `src/PayLink.Worker/` (whole project: `PayLink.Worker.csproj`, `Program.cs`, `EventHandlers.cs`, `NotificationWorker.cs`, `RabbitMqConsumerService.cs`, `SchemaReadyGate.cs`, `Dockerfile`)
- `tests/PayLink.Tests/MessagingTests.cs` (17 tests)
- `docs/adr/0002-event-driven-notifications-and-reconciliation.md`

Changed (replace the file)
- `src/PayLink.Infrastructure/Persistence/PayLinkDbContext.cs` (adds the `OutboxMessages` set and mapping), `src/PayLink.Infrastructure/DependencyInjection.cs` (registers `IOutboxStore`), `src/PayLink.Infrastructure/PayLink.Infrastructure.csproj` (adds `RabbitMQ.Client` 7.1.2)
- `src/PayLink.Api/Program.cs`, `src/PayLink.Api/appsettings.json` (adds the `RabbitMq` section), `src/PayLink.Api/Endpoints/{ApiErrors,NotificationEndpoints,ReconciliationEndpoints}.cs`
- `PayLink.slnx` (adds the worker project), `Dockerfile` (copies the worker csproj for the restore), `docker-compose.yml` (adds `rabbitmq` and `worker`), `.env.example` (adds `RABBITMQ_PASSWORD`, optional)
- `scripts/deploy.sh`, `scripts/rollback.sh` (the worker image is tagged and rolled back too), `.github/workflows/ci.yml` (step name), `docs/deployment.md`, `README.md`, `PROGRESS.md`

Delete
- `src/PayLink.Api/NotificationWorker.cs` (now in the worker project)
- `src/PayLink.Api/PaymentProcessingRegistration.cs` (now in Infrastructure)

If your local `PayLinkDbContext.cs`, `DependencyInjection.cs`, `Program.cs` or an endpoint file has changes that are not in the files you sent me, merge instead of replacing.

## After applying
1. `dotnet build PayLink.slnx`, then `dotnet test PayLink.slnx`, then `dotnet format PayLink.slnx` (the CI lint step fails on formatting).
2. Create the migration (do not copy one from another machine) and review it. It should only create `outbox_messages`:

       dotnet ef migrations add AddOutbox --project src/PayLink.Infrastructure/PayLink.Infrastructure.csproj --startup-project src/PayLink.Api/PayLink.Api.csproj --output-dir Persistence/Migrations

   The API applies migrations on startup.
3. `docker compose up --build`. Check `docker compose ps` (db, rabbitmq, api, worker, mock-billers), the worker log ("Consuming the queue ...") and http://localhost:15672.
4. Try these by hand (this is also the demo):
   - Pay a bill, then `GET /api/customers/{id}/notifications`: SMS and push appear within about 2 seconds.
   - `docker compose stop rabbitmq`, pay a bill: the payment completes, the messages do not appear, and `outbox_messages` has a row with `published_at` empty. `docker compose start rabbitmq`: the messages appear without any other action.
   - `POST /api/admin/simulate/provider-outage` with `{ "channel": "Sms", "down": true }`, pay a bill: the SMS is retried and ends as `Undelivered`, the push is `Sent`, the payment stays `Completed` (hard case 5).
   - `POST /api/admin/reconciliation/run` returns 202; the report appears in `GET /api/admin/reconciliation/runs` a moment later.
5. Commit (one commit is enough, the tests are in the same one): `Move Notifications and Reconciliation to a worker service over RabbitMQ (outbox pattern)`. Open a pull request into `main`.

## Known limits (written in the ADR)
- At-least-once delivery: duplicates are possible and handled; there are no publisher confirms yet.
- The outbox row is written right after the payment is saved, not in the same transaction.
- API and worker share one database; the settings cache is per process (the worker loads it at start).
- There is no scheduler for the nightly run yet: reconciliation is started by the admin endpoint.
- No integration test against a real RabbitMQ yet (the handlers, relay and observer are unit tested).
