# Patch 09a - Change fees and limits without redeploying (FR-24), TDD step 1: RED

## Files
New: `src/PayLink.Application/Abstractions/ISettingsStore.cs`, `src/PayLink.Application/Settings/SettingsService.cs` (skeleton),
`src/PayLink.Application/Settings/RuntimeSettings.cs` (skeleton), `tests/PayLink.Tests/SettingsServiceTests.cs`, `tests/PayLink.Tests/RuntimeSettingsTests.cs`
Changed (replace): `src/PayLink.Application/Fraud/FraudModels.cs` (adds `DailyLimitBasic` and `DailyLimitVerified` to `FraudOptions`, with the brief defaults)

## Apply
Start from an up-to-date `main` (after the audit-log pull request is merged), on a new branch `feature/runtime-settings`. Copy the files to the same relative paths.

## Expected result
`dotnet build` succeeds. `dotnet test` FAILS in the 23 new tests (NotImplementedException or a failed Assert.Throws); all the old tests pass. Commit exactly this state on its own:

    Add failing tests for editable fees and limits (FR-24)

Needs the audit-log patches (08a, 08b, 08c) already applied: the tests use `FakeAuditLog` and `AuditRecord`.
