# Patch 08a - Audit log (FR-25), TDD step 1: RED

## Files
New: `src/PayLink.Domain/Audit/AuditRecord.cs` (skeleton), `src/PayLink.Application/Abstractions/IAuditLog.cs`,
`tests/PayLink.Tests/AuditRecordTests.cs`, `tests/PayLink.Tests/CustomerProfileAuditTests.cs`
Changed: `src/PayLink.Application/Accounts/CustomerProfileService.cs` (adds the audited overloads as `NotImplementedException` skeletons only)

## Apply
Copy the files to the same relative paths. Do not replace the whole repository.

## Expected result (this is the point of the step)
`dotnet build` succeeds. `dotnet test` FAILS: the 14 new tests fail with `NotImplementedException` (or a failed `Assert.Throws`).
All the old tests still pass. Commit exactly this state on its own:

    Add failing tests for the audit log (FR-25)

Do not fix the tests in this commit. The next patch (08b) writes the code that makes them pass.
