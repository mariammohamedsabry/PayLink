# ADR 0002: Notifications and reconciliation are event-driven (outbox + RabbitMQ + worker service)

Status: accepted (December 2026)

## Context

Until patch 10 the API process did everything. `PaymentNotificationObserver` wrote the customer's messages to the `notifications` table, a `NotificationWorker` inside the API polled that table, and a reconciliation run was one synchronous HTTP request (`POST /api/admin/reconciliation/run`) that waited for the biller's settlement file.

Problems with that:

- A slow or broken part of Notifications or Reconciliation shares the process, threads and database connections of the payment API.
- Reconciliation holds an HTTP request while a biller answers (up to 60 seconds of HttpClient timeout).
- Payment Processing, Notifications and Reconciliation are separate modules on paper but are deployed together, so they cannot scale or fail separately.
- The brief asks to evolve Notifications and Reconciliation to an event-driven or service-based style, running in docker compose.

Forces: a payment must never fail or slow down because of a notification (hard case 5); a payment outcome must not be lost when a component is down; the team is small and the stack runs on one machine; the change must not touch Payment Processing beyond one observer.

## Options

| | A. Keep polling inside the API | B. Outbox table + RabbitMQ + worker service | C. Publish to RabbitMQ directly from `PaymentService` | D. Kafka |
|---|---|---|---|---|
| Event survives a broker outage | n/a | Yes, it waits in the `outbox_messages` table | No, the event is lost or the payment fails | Same problem as C unless an outbox is added |
| Payment path depends on the broker | No | No (only the relay does) | Yes | Yes unless an outbox is added |
| Notifications and reconciliation fail and scale apart from the API | No | Yes, own container | Yes | Yes |
| Extra moving parts | None | Broker, relay, worker | Broker, worker | Broker with a heavier setup (Zookeeper-less KRaft, partitions, offsets), worker |
| Fit for 100 payments/s on one laptop | Yes | Yes | Yes | Overkill |
| Effort and risk for this project | None, but the brief is not met | Medium | Medium, with the risk above | High |

## Decision

Option B.

- **Producer (API):** `PaymentEventObserver` (the existing Observer extension point, `IPaymentObserver`) writes `payment.completed` and `payment.refunded` to the `outbox_messages` table. `OutboxRelayWorker` sends them to the topic exchange `paylink.events` every second, oldest first, and marks them published. If the broker is down the relay stops at the first failure and tries again; payments are not affected.
- **Broker:** RabbitMQ with one durable topic exchange, durable queues `paylink.notifications` (payment outcomes and the provider-outage switch) and `paylink.reconciliation` (reconciliation requests), and a dead-letter queue `paylink.dead-letter`. The API declares the queues too, so an event sent before the worker ever started waits in its queue.
- **Consumer (`PayLink.Worker`, its own container):** `PaymentOutcomeHandler` queues the SMS and push messages; `NotificationWorker` delivers them and retries (FR-23); `ReconciliationRequestHandler` runs `ReconciliationService`. A message is acknowledged only after its handler finished; after 3 failed attempts it goes to the dead-letter queue.
- **Reconciliation API:** `POST /api/admin/reconciliation/run` validates the biller, publishes a request and answers `202 Accepted`. The report is read from `GET /api/admin/reconciliation/runs`.

## Consequences

Good:

- Notifications and reconciliation run in their own process. A hung biller or a broken SMS provider cannot slow the payment API.
- No event is lost when the broker, the worker or the API restarts: events wait in the outbox table or in durable queues.
- Payment Processing did not change except for which observer is registered (`PaymentEventObserver` instead of `PaymentNotificationObserver`). `PaymentNotificationObserver` and `NotificationDeliveryService` are reused by the worker.

Costs and limits we accept:

- **At-least-once delivery.** An event can arrive twice (for example the relay sends it and the process stops before saving). The consumer ignores a payment that already has its messages; reconciliation runs are safe to repeat.
- **Eventual consistency.** A customer's messages appear about 1 to 2 seconds after the payment instead of immediately.
- **The outbox row is written right after the payment is saved, not in the same database transaction.** This is the same gap as before (the observer was always called after the save and its failure never changes the payment). Closing it would mean writing the outbox row inside `PaymentRepository`'s transaction; it is the next improvement if the course wants strict atomicity.
- **No publisher confirms yet.** The publisher stops when the connection or channel fails, but a message accepted by the connection and lost before the broker stores it is not detected. Publisher confirms are the next step.
- **One shared database.** The worker reads `payments` and writes `notifications` and the reconciliation tables in the same SQL Server database as the API (see ADR 0003 for who owns which tables). It is a service split of the process, not of the data.
- **Settings cache per process.** The editable fee and limit values (FR-24) are cached in memory in each process. The worker loads them when it starts; a change made later reaches the worker after its next restart. Fees are stored on the payment, so this does not change a payment that already exists.
- **Operations.** One more container (RabbitMQ), a named volume for its data, and a worker image that the deploy and rollback scripts now handle too.

## Alternatives rejected

- **A (status quo):** does not meet the brief and keeps the coupling.
- **C:** the payment path would depend on the broker, which is exactly what hard case 5 forbids.
- **D (Kafka):** ordering per partition and replay are not needed here; the operational cost is not justified for one laptop and two consumers.
