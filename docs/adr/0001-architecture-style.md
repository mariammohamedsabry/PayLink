# ADR 0001: Architecture style (layered modular monolith with one extra service)

Status: accepted (Phase 1 decision, confirmed in Phase 2; extended by ADR 0002)

## Context

PayLink holds customers' money. The system must be correct (no double charge, no negative balance), easy to extend with new billers, and able to handle the busiest day of the month. The team is small, the stack runs on one machine with docker compose, and the project is graded on design clarity and on how well the architecture absorbs change (hard case 8, the ElectroCo v2 change request).

## Options

| | A. Layered modular monolith | B. Hexagonal (ports and adapters) as the main structure | C. Microservices from the start |
|---|---|---|---|
| Money operations in one database transaction (hold, finalise, refund) | Yes | Yes | No, needs sagas or two-phase commit |
| Number of deployables and moving parts | 1 | 1 | 6 or more |
| Adding a biller or changing a biller API | One adapter | One adapter | One adapter, plus deployment of that service |
| Testing without a database or network | Yes, with ports | Yes, natural fit | Yes, but needs contract tests between services |
| Cost for a small team in 3 weeks | Low | Low to medium | High |
| Risk of distributed failures on the money path | None | None | High |

## Decision

Option A, using the ports of B where a module talks to the outside world.

- `PayLink.Domain`: entities, the payment life cycle, fee strategies, the money type. No dependencies.
- `PayLink.Application`: use cases and rules (payment processing, fraud chain, notifications, reconciliation, settings, audit) and the ports (`IPaymentRepository`, `IBillerGateway`, `IMessagePublisher`, ...). Depends on Domain only.
- `PayLink.Infrastructure`: SQL Server and EF Core, biller adapters, RabbitMQ. Implements the ports.
- `PayLink.Api`: REST endpoints and the background jobs that belong to the API.
- `PayLink.Worker`: the one separate service, added in ADR 0002 for the parts that are allowed to be asynchronous (notification delivery and reconciliation runs).

The dependency rule is one way: Api and Worker, then Infrastructure, then Application, then Domain. The money path (fraud checks, hold, biller call, completion, refund) stays inside one process and one database transaction per step, so correctness does not depend on a network between services.

## Consequences

Good:
- Correctness of money movements is simple to reason about and test (the concurrency and duplicate tests run against the real rules).
- The change request showed the style working: ElectroCo API v2 touched only the ElectroCo adapter and one configuration value.
- One solution, one pipeline, one deploy and rollback.

Costs we accept:
- Modules are separated by folders, namespaces and ports, not by processes. Nothing stops a developer from breaking the rule except review and tests.
- The API scales as a whole, not per module. Where that matters (notifications, reconciliation) ADR 0002 moved the work out.
- One shared database for all modules (see ADR 0003).

## Alternatives rejected

- **C (microservices):** distributed transactions around the wallet would be the biggest risk in a system whose first rule is correct money. The operational cost is not justified for one laptop.
- **B as the only style:** hexagonal ideas are used for the ports, but a full hexagon with separate packages per adapter would add ceremony without new benefit at this size.
