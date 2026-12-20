# Patch 10 - Refactor step for the first TDD feature (fraud checks, FR-18/19/21 and agent commission, FR-17)

The first test-first feature (Step 5 in PROGRESS.md) was committed as red and green but never got its refactor commit. This patch is that step. Behaviour does not change.

## Files (replace)
- `src/PayLink.Application/Payments/PaymentService.cs`
  - The fraud check is a required constructor argument. The "no fraud check configured" case is gone (same idea as the audit log in 08c): a payment can no longer skip the fraud rules by accident.
  - The three copies of "reject the payment, save it, return the result" are one private method, `RejectAsync`.
  - The agent commission calculation moved out of `CompleteAsync` into `CalculateCommissionAsync`.
- `tests/PayLink.Tests/PaymentTestSupport.cs`: `ScriptedFraudCheck.AllowAll` for tests that are not about fraud.
- `tests/PayLink.Tests/PaymentServiceTests.cs`, `PaymentExtrasTests.cs`, `NewBillerTests.cs`, `ReconciliationServiceTests.cs`, `UnknownPaymentTests.cs`, `CustomerPaymentServiceTests.cs`: pass the fraud check to the constructor.

## Check
`dotnet build`, `dotnet test` (all green, 214 tests), `dotnet format PayLink.slnx`. No migration is needed.

## Branch and commit
Start from an up-to-date `main` (after the runtime-settings pull request is merged):

    git checkout main
    git pull
    git checkout -b refactor/fraud-and-commission

Commit:

    Make the fraud check required and tidy the payment service (refactor of the fraud checks)

Open the pull request into `main` and merge it with **Merge commit** (not squash).
