# Change request: ElectroCo API v2

Commit: `daeb68c` (2026-12-20, merged by PR #8).
Brief reference: section 2.4 and Phase 2 item 5: "apply the ElectroCo API v2 change. The report lists exactly which files changed and shows that the other modules did not."

## 1. What ElectroCo changed

| | v1 | v2 |
| :--- | :--- | :--- |
| Payment request fields | `reference`, `meterNumber`, `amount` | `paymentReference`, `meterNo`, `amountPiasters` |
| Amount unit | pounds | piasters (1 pound = 100 piasters) |
| Authentication | none | every request carries an `X-Signature` header (HMAC-SHA256 of the request values) |
| Paths | `electroco/...` | `electroco/v2/...` |
| Payment answer | HTTP status decides | body `result`: `PAID` or `REJECTED` with a reason code |

## 2. How the design absorbed it

PayLink already talks to every biller through the `IBillerGateway` port (Adapter pattern), and Payment Processing only knows that port. The change is therefore a second adapter for ElectroCo, chosen by one configuration value:

```csharp
if (endpoints.ElectroCoApiVersion == 2)
    AddBiller(services, new ElectroCoV2Gateway(NewClient(endpoints.ElectroCoBaseUrl), endpoints.ElectroCoSigningSecret));
else
    AddBiller(services, new ElectroCoGateway(NewClient(endpoints.ElectroCoBaseUrl)));
```

`ElectroCoV2Gateway` converts pounds to piasters (and back for inquiries), builds the new field names, signs each request and maps `PAID` and `REJECTED` to `Confirmed` and `Refused`. Any other answer (HTTP error, bad signature) throws, so the payment becomes Unknown and the money stays held, exactly as with v1. The version is set with `Billers:ElectroCo:ApiVersion` (`1` or `2`); v1 stays in the code, so going back is a configuration change.

## 3. Files changed for v2

| File | Change |
| :--- | :--- |
| `src/PayLink.Infrastructure/Billers/ElectroCoV2Gateway.cs` | New adapter (101 lines) |
| `src/PayLink.Infrastructure/Billers/BillerGatewayRegistration.cs` | Version switch, `ElectroCoApiVersion` and `ElectroCoSigningSecret` added to `BillerEndpoints` |
| `src/PayLink.Api/appsettings.json` | `"ElectroCo": { "ApiVersion": 2, "SigningSecret": ... }` |
| `docker-compose.yml` | `Billers__ElectroCo__ApiVersion`, `Billers__ElectroCo__SigningSecret`, and the mock's `ElectroCoSecret` |
| `src/PayLink.MockBillers/Program.cs` | v2 endpoints with signature check (`/electroco/v2/payments`, `/bills`, `/payments/{reference}`, `/settlement`) |
| `tests/PayLink.Tests/ElectroCoV2GatewayTests.cs` | New, 8 tests (132 lines) |

The 8 tests cover the new field names, piasters and signature; a refusal with the biller's reason; a server error or bad signature throwing so the payment becomes Unknown; a missing meter number; inquiry conversion back to pounds; no bill found; finding a payment; and the settlement list.

## 4. Files in the same commit that are not part of v2

`daeb68c` also contains two other pieces of work from the same day: the Unknown-payment re-query (1, 5 and 15 minutes) and reconciliation. Those files are listed here so that the v2 list above is not mistaken for the whole commit.

- Unknown re-query: `UnknownPaymentRetryService.cs`, `UnknownPaymentWorker.cs`, `PaymentOptions.cs`, `IPaymentRepository.cs`, `PaymentRepository.cs`, one added line in `PaymentService.cs` (`payment.PlanStatusCheck(...)`), and `Payment.cs` (+33 lines).
- Reconciliation: `ReconciliationService.cs`, `ReconciliationRun.cs`, `IReconciliationStore.cs`, `ReconciliationStore.cs`, `ReconciliationEndpoints.cs`, the `PayLinkDbContext.cs` mapping, and the reconciliation tests.
- Shared reporting interface (`BillerReporting.cs`, `JsonBillerReporting.cs`): the three existing adapters gained about 10 lines each to implement `IBillerReporting`, because reconciliation needs a settlement file from every biller. This is part of reconciliation, not of v2. `ElectroCoV2Gateway` implements the same interface.

## 5. What did not change

Checked with `git diff --stat daeb68c^ daeb68c -- <paths>`, which prints nothing for all of these:

- the port and the factory: `src/PayLink.Application/Payments/BillerGateway.cs` (`IBillerGateway`, `BillerGatewayFactory`)
- Fees: `src/PayLink.Application/Fees/`, `src/PayLink.Domain/Fees/`
- Fraud checks: `src/PayLink.Application/Fraud/`
- Notifications: `src/PayLink.Application/Notifications/`, `src/PayLink.Domain/Notifications/`
- Accounts and Wallet: `src/PayLink.Application/Accounts/`, `src/PayLink.Application/Wallet/`, `src/PayLink.Domain/Accounts/`, `src/PayLink.Domain/Wallet/`
- Biller Catalog: `src/PayLink.Application/BillerCatalog/`, `src/PayLink.Domain/Billers/`

In `src/PayLink.Domain/Payments/`, only `Payment.cs` changed (+33 lines, for the re-query schedule). The life cycle table `PaymentLifecycle.cs` did not change. The one line added to `PaymentService.cs` belongs to the Unknown re-query, not to v2: with the adapter in place, the payment flow needed no change for the new version.

To reproduce:

```
git show --stat daeb68c
git diff --stat daeb68c^ daeb68c -- src/PayLink.Application/Payments/BillerGateway.cs src/PayLink.Application/Fees src/PayLink.Application/Fraud src/PayLink.Application/Notifications
```

## 6. Limits

- The signing secret in `appsettings.json` and `docker-compose.yml` is a development value (`dev-electroco-secret`, overridable with the `ELECTROCO_SECRET` environment variable). A real deployment would inject it from a secret store.
- The v2 mock is written by me from the brief's description (field names, piasters, signature); the real ElectroCo contract may differ in details such as which values are signed.
