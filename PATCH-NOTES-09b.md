# Patch 09b - Change fees and limits without redeploying (FR-24), TDD step 2: GREEN

Makes the 23 failing tests from patch 09a pass, and wires the feature into the database and the API.

## Files
New: `src/PayLink.Application/Settings/EditableSettings.cs`, `src/PayLink.Domain/Settings/SettingOverride.cs`,
`src/PayLink.Infrastructure/Persistence/SettingsStore.cs`, `src/PayLink.Infrastructure/Persistence/SettingsCache.cs`,
`src/PayLink.Api/Endpoints/SettingsEndpoints.cs`
Changed (replace the file): `src/PayLink.Application/Settings/SettingsService.cs`, `src/PayLink.Application/Settings/RuntimeSettings.cs`,
`src/PayLink.Infrastructure/Persistence/PayLinkDbContext.cs`, `src/PayLink.Infrastructure/Persistence/FraudDataSource.cs`,
`src/PayLink.Infrastructure/DependencyInjection.cs`, `src/PayLink.Api/PaymentProcessingRegistration.cs`,
`src/PayLink.Api/Program.cs`, `src/PayLink.Api/appsettings.json`

If your local `PayLinkDbContext.cs`, `DependencyInjection.cs` or `Program.cs` has changes that are not in the repository you sent me, merge instead of replacing.

## How it works
- 12 values can be edited (`EditableSettings.All`): payment minimum and maximum, the two daily limits, the agent commission rate, and the fee values of ElectroCo, AquaCo, TopUpNet and NetCo. Secrets, connection strings and the biller timeout are not editable on purpose.
- `PUT /api/admin/settings/{key}` with body `{ "value": "3.00" }` and the headers `X-Admin-Key`, `X-Actor`, `X-Reason`. `GET /api/admin/settings` lists the values in force now.
- A change is validated (number, range, minimum <= maximum, basic limit <= verified limit), stored in the new `settings` table and audited (`SettingChanged`) in the same `SaveChanges`.
- `PaymentOptions`, `FraudOptions` and `IFeeCalculator` are now **scoped** and built per request from `SettingsCache` (appsettings.json + stored changes), so the next payment uses the new value. At start-up the stored changes are loaded back into the cache.
- The daily limit used by the fraud rules now comes from `FraudOptions` (new `Limits` section in `appsettings.json`), not from numbers fixed in the code.

## After applying
1. `dotnet build` then `dotnet test`: the 23 tests of 09a pass and nothing else breaks.
2. Create the migration (do not copy one from another machine) and review it. It should only create the `settings` table:

       dotnet ef migrations add AddSettings --project src/PayLink.Infrastructure/PayLink.Infrastructure.csproj --startup-project src/PayLink.Api/PayLink.Api.csproj --output-dir Persistence/Migrations

3. Try it with `docker compose up --build`: change `Fees:ElectroCo:Fixed`, then ask for a bill inquiry and see the new fee without a restart.
4. Commit tests passing as their own commit (migration included): `Implement editable fees and limits (FR-24)`.

## Known limits (next step, refactor 09c)
- `CustomerProfile.DailyPaymentLimit` (domain) still has 5000 / 30000 fixed in the code. The fraud rules no longer use it, but the answer of the upgrade endpoint (`CustomerProfileResult.DailyPaymentLimit`) still shows the old numbers after an admin changes a limit. The refactor step removes it and takes the limit from `FraudOptions`.
- The audit record of a setting change stores who, when, why and which key, but not the old and new value (the 09a tests fix the record's reason to the admin's text). The new value is in the `settings` table with its `updated_at`.
- The cache lives in the application's memory: fine for the single API container in docker compose; several API instances would need a shared cache.
- The Payments:MinimumPayment / MaximumPayment values do not change the per-service ranges stored in the biller catalog (those have their own check constraint of 5-10,000).
