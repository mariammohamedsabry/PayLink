# Patch 08c - Audit log (FR-25), TDD step 3: REFACTOR

Behaviour does not change. Cleanup after the green step.

## Files (replace / add)
- `src/PayLink.Application/Accounts/CustomerProfileService.cs`: the old unaudited `BlockAsync(userId)`-style methods are removed, so an administrative action can no longer skip the audit log. The audit log is now a required constructor argument (no more "no audit log configured" case) and the three methods share one private method.
- `tests/PayLink.Tests/CustomerProfileServiceTests.cs`: the old tests now call the audited methods.
- `tests/PayLink.Tests/AuditActorTests.cs`: new, covers `AuditActor`.

## Check
`dotnet build`, `dotnet test` (all green), `dotnet format PayLink.slnx`. No migration is needed.

## Commit
    Remove unaudited admin methods and tidy the audit code (FR-25)

Then open the pull request into `main` and merge it with **Merge commit** (not squash), so the three commits (red, green, refactor) stay in the history as the TDD evidence.
