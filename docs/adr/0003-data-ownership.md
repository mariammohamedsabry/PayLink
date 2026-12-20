# ADR 0003: Who owns which data

Status: accepted (December 2026)

## Context

There is one SQL Server database. Since ADR 0002 two processes use it: the API and the worker service. We need a rule that says which module writes which tables, so that modules stay changeable and a future split into separate databases is possible.

## Options

| | A. One database, each table has one owning module that writes it | B. One database, any module writes any table | C. One database per service |
|---|---|---|---|
| Atomic hold, completion and refund on the wallet | Yes | Yes | No (needs sagas) |
| Clear responsibility and review | Yes | No | Yes |
| Future split of a module | Possible: the owner already controls its tables | Hard | Already done |
| Operational cost | Low | Low | High (several databases to migrate, back up, deploy) |

## Decision

Option A. Every table has one owning module. Other modules read through the owner's port or, for reporting, through read-only queries; they never write it.

| Module | Tables it owns (writes) |
|---|---|
| Accounts and Wallet | `users`, `customer_profiles`, `wallets`, `journal_transactions`, `ledger_entries`, `holds`, `top_ups` |
| Biller Catalog | `billers`, `biller_services`, `service_input_fields` |
| Payment Processing | `payments`, `payment_status_changes` |
| Notifications (worker delivers) | `notifications` |
| Reconciliation (worker runs) | `reconciliation_runs`, `reconciliation_differences` |
| Settings | `settings` |
| Audit | `audit_records` |
| Messaging (outbox, written by Payment Processing's observer, sent by the API relay) | `outbox_messages` |

Process view: the API writes everything except `notifications` and the reconciliation tables, which the worker writes. The worker reads `payments` (to build the message) and calls the same application services as the API for reconciliation, which can complete or fail an Unknown payment through `PaymentService`.

Rules that follow:
- A balance is never stored: it is the sum of `ledger_entries` (FR-5). Only the Accounts and Wallet module creates journal transactions.
- Every journal transaction gets an audit record in the same save (FR-25).
- `holds.payment_id` points to `payments`; `notifications` and the outbox refer to a payment by its reference string, not by a foreign key, so they can move to another store later.
- Schema changes are EF Core migrations stored in the repository, applied by the API at start-up. The worker waits for them and never migrates.

## Consequences

Good:
- Each table has one place to look when something is wrong; admin and customer actions are audited in one scheme.
- The money path stays transactional.

Costs and limits we accept:
- The rule is a convention checked in review, not enforced by the database. Nothing stops a module from writing another module's table.
- The API and the worker are coupled through the schema: a migration must be backward compatible while both run.
- The editable settings (FR-24) are cached per process, so the worker sees a change only after it restarts. Fees are stored on the payment, so existing payments are not affected.

## Alternatives rejected

- **B:** no ownership means no clear place for rules like the audit record or the ledger invariants.
- **C:** the wallet and the payment must change together; splitting their data would need sagas, which this project does not need.
