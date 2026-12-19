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

## Next
4. Payment endpoints (inquiry, pay, get by reference, TopUpNet callback) + wallet/account endpoints (20 total) + OpenAPI.
5. Notifications (Observer, retry, hard case 5), Fraud chain (daily limit, velocity), Reconciliation (hard case 7), agent commission.
6. CI: coverage + images + deploy; ADRs; ElectroCo v2 change; report; demo.
