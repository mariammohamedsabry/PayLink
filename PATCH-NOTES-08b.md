# Patch 08b - Audit log (FR-25), TDD step 2: GREEN

Makes the 14 failing tests from patch 08a pass, and stores the audit log in the database.

## Files
New: `src/PayLink.Application/Abstractions/IAuditActor.cs`, `src/PayLink.Application/Audit/AuditActor.cs`,
`src/PayLink.Infrastructure/Persistence/AuditLog.cs`, `src/PayLink.Api/Endpoints/AuditHeaders.cs`
Changed (replace the file): `src/PayLink.Domain/Audit/AuditRecord.cs`, `src/PayLink.Application/Abstractions/IAuditLog.cs`,
`src/PayLink.Application/Accounts/CustomerProfileService.cs`, `src/PayLink.Infrastructure/Persistence/PayLinkDbContext.cs`,
`src/PayLink.Infrastructure/DependencyInjection.cs`, `src/PayLink.Api/Endpoints/{AccountEndpoints,PaymentEndpoints,CallbackEndpoints}.cs`

If the local `PayLinkDbContext.cs`, `DependencyInjection.cs` or an endpoint file has changes that are not in the repository you sent me, merge instead of replacing.

## How it works
- Admin actions on a customer (upgrade, block, unblock) need two headers: `X-Actor` (who, for example `support:7`) and `X-Reason` (why). Without them the API answers 400. The audit record is saved in the same `SaveChanges` as the change.
- Every money movement: `PayLinkDbContext` adds one audit record for each new `JournalTransaction` in the same save (NFR-05). The actor is `customer:{id}`, `agent:{id}`, `biller:topupnet`, or `system` for background workers.

## After applying
1. `dotnet build` then `dotnet test`: all tests pass, including the 14 new ones.
2. Create the migration (do not copy one from another machine) and review it. It should only create `audit_records`:

       dotnet ef migrations add AddAuditLog --project src/PayLink.Infrastructure/PayLink.Infrastructure.csproj --startup-project src/PayLink.Api/PayLink.Api.csproj --output-dir Persistence/Migrations

   The app applies migrations on startup, so no `database update` is needed for docker compose.
3. Commit the tests passing as their own commit (migration included), for example: `Implement the audit log (FR-25)`.

## Not covered yet (next steps)
Admin actions on billers and services, agent registration, reconciliation runs and the outage switch are not audited yet. The old unaudited `BlockAsync(userId)` style overloads are still there; the refactor step removes them.
