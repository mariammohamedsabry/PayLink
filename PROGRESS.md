# PROGRESS (Phase 2)

## Done
- Phase 1 docs + Docker/CI skeleton (tag `phase-1`)
- Accounts/Wallet domain + application services; Biller Catalog (module + admin endpoints)
- **Step 1 (this drop):** Payment life cycle (section 2.5), Payment entity + history, fee strategies
  (fixed / percentage / tiered / promotion), PaymentService (idempotency, hold, biller call with timeout,
  refusal -> refund, callbacks), BillerGateway (Adapter) + factory, ports (IPaymentRepository, IPaymentLedger),
  `JournalTransaction.CreatePaymentCompletion`.
- Hard cases covered by tests: 1 (duplicate), 2 (timeout), 3 (refusal), 4 (concurrency), 6 (duplicate callback).

- **Step 2 (this drop):** `payments` and `payment_status_changes` tables (EF mapping), unique index on (customer, idempotency key), FK holds -> payments, `PaymentRepository`, `PaymentLedger` (wallet row lock + atomic hold), DI registration. Migration: `AddPayments`.
- **Step 3 (this drop):** `PayLink.MockBillers` (ElectroCo JSON, AquaCo XML, TopUpNet async + callback; each can be told to fail via `/admin/{biller}/mode`), three adapters in `Infrastructure/Billers`, gateway tests, compose service `mock-billers`, API wiring. Hard cases 2, 3, 6 verified over real HTTP.
- **Step 4 (this drop):** customer API: register, wallet, history, top-up, bill inquiry (live + local quote), pay with `Idempotency-Key`, payment list/detail, support lookup, TopUpNet callback (shared secret), upgrade to verified, OpenAPI at `/openapi/v1.json` + Swagger UI at `/docs`. `CustomerPaymentService` validates inputs and limits from the biller catalog. Fees and limits come from `appsettings.json`. `PaymentService` now resolves the biller integration before holding money.
- **Step 5 (this drop, tests first):** fraud checks as a chain (blocked account, daily limit, velocity -> 10 minute block), support block/unblock, agent commission (40% of the fee, credited to the agent wallet when the payment completes), notifications (observer queues SMS + push, background worker delivers and retries 3 times, then Undelivered), agent registration, provider outage switch for the demo. Hard case 5 covered by a test and checked over HTTP.
- **Step 6 (this drop):** ElectroCo API v2 change request (`ElectroCoV2Gateway`, chosen by `Billers:ElectroCo:ApiVersion`), re-query of Unknown payments after 1, 5 and 15 minutes (`UnknownPaymentRetryService` + worker), reconciliation against settlement files with a stored report (`ReconciliationService`, admin endpoints; hard case 7), test for hard case 8 (a new biller is only an adapter). Biller settings now come from configuration through one lookup, so `Program.cs` does not change when a biller changes.

- **Step 7 (CI/CD, audit, settings):** coverage + images + local deploy with health check and rollback (patch 07); audit log FR-25 (08a-c) and editable fees and limits FR-24 (09a-c), each test first; refactor of the fraud checks (10).
- **Step 8 (event-driven Notifications and Reconciliation, patch 11):** outbox table + relay in the API, RabbitMQ in compose, a separate worker service (`src/PayLink.Worker`) that consumes payment outcomes (queues and delivers the messages) and reconciliation requests. `POST /api/admin/reconciliation/run` now answers 202 and the report is read from `/runs`. Migration: `AddOutbox`. See `docs/adr/0002-event-driven-notifications-and-reconciliation.md`.

## Next
- ADR 0001 (architecture style) and ADR 0003 (who owns which data), one-page analysis of performance, availability and modifiability.
- Load test (100 payments per second for 1 minute), pattern notes, prompt log entries for Phase 2.
- API integration tests on SQL Server (WebApplicationFactory) once CI has a database service.
- Final report, demo video, README check, tag `final`.
