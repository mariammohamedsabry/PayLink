# Performance, availability and modifiability of the chosen architecture

One page for the architecture decision records (ADR 0001 to 0003). Numbers in the measured section come from the load test and are filled in from real runs; nothing here is estimated.

## Performance

Target (brief, section 3.4): 100 payments per second sustained for 1 minute against the mock billers.

What helps:
- The money path is one process and one database; no network hop between wallet, payment and fraud checks.
- The wallet is protected by a row lock while funds are held, so two payments from the same wallet never overspend; payments from different wallets do not wait for each other.
- Slow work is off the request path: notification delivery and reconciliation run in the worker (ADR 0002). A payment only writes one outbox row.
- Biller calls have a 10 second timeout (section 2.6), so a slow biller cannot hold a request thread for long.

What limits it:
- One SQL Server instance is the shared bottleneck for all payments.
- The mock AquaCo answers in 2 to 4 seconds by design, so a run that includes it measures that delay, not PayLink.
- The fraud rules read recent payments of the account on each request.

Measured (to be filled from the load test, see `scripts/load-test`): payments per second, 95th percentile latency, error rate, number of double charges (must be 0), number of negative balances (must be 0).

## Availability

- A biller outage affects only that biller: each biller has its own adapter, timeout and status handling, so payments to the other billers continue (brief, resilience target).
- A payment that times out becomes Unknown and is never refunded automatically; it is checked again after 1, 5 and 15 minutes and then waits for reconciliation.
- A broken notification provider or a stopped worker does not stop payments: the event waits in the outbox table or in a durable RabbitMQ queue and is delivered when the part comes back (shown in the demo by stopping RabbitMQ).
- A broker that is down delays messages by the length of the outage; it never loses them or fails a payment.
- Single points of failure that remain: the one API instance, the one database, the one broker. They are accepted for a local deployment; the deployment comparison explains what a cloud setup would add.

## Modifiability

- New biller: one adapter that implements `IBillerGateway` and `IBillerReporting`, plus one line in `AddBillerGateways` and configuration (hard case 8). Payment Processing, Fees and the catalog do not change.
- Biller API change: ElectroCo v2 changed names, units (pounds to piasters) and added signing inside `ElectroCoV2Gateway` only, chosen by `Billers:ElectroCo:ApiVersion`.
- New fee rule: a new `IFeeCalculator` strategy; values are editable without redeploying (FR-24).
- New fraud rule: a new link in the fraud chain.
- New notification channel: a new `INotificationSender`; the retry rules are shared.
- Moving a module to its own service later is possible because each table has one owner (ADR 0003) and modules talk through ports and events.
