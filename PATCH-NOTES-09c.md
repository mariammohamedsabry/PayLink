# Patch 09c - Change fees and limits without redeploying (FR-24), TDD step 3: REFACTOR

Cleanup after the green step. The only visible change: the daily limit shown after an upgrade is the limit in force now.

## Files (replace / add)
- `src/PayLink.Domain/Accounts/CustomerProfile.cs`: `DailyPaymentLimit` (5000 / 30000 fixed in the code) is removed. The limit is business configuration, not part of the entity.
- `src/PayLink.Application/Fraud/FraudModels.cs`: `FraudOptions.DailyLimitFor(VerificationLevel)` is the one place that picks the limit of an account.
- `src/PayLink.Application/Accounts/CustomerProfileService.cs`: takes `FraudOptions` and reports `DailyLimitFor(...)` in its result.
- `src/PayLink.Infrastructure/Persistence/FraudDataSource.cs`: uses `DailyLimitFor(...)` instead of its own if/else.
- `tests/PayLink.Tests/AccountsAndWalletDomainTests.cs`, `CustomerProfileServiceTests.cs`, `CustomerProfileAuditTests.cs`: updated to the new constructor / removed property; one new test (the upgrade reports an edited limit).
- `tests/PayLink.Tests/FraudOptionsTests.cs`: new, covers `DailyLimitFor`.

## Check
`dotnet build`, `dotnet test` (all green: 214 tests), `dotnet format PayLink.slnx`. No migration is needed.

## Commit
    Take the daily limit from the options, not from the entity (FR-24)

Then push the branch (it carries the red, green and refactor commits), open the pull request into `main` and merge it with **Merge commit** (not squash).
