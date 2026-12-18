# Patch 06 — Biller Catalog (FR-6 and FR-7)

## Scope

Adds the Biller Catalog module without changing the existing Accounts & Wallet business behaviour.

### New domain model
- `Biller`: unique integration code, display name, description, active status.
- `BillerServiceItem`: service code, amount range, EGP currency, inquiry mode, active status.
- `ServiceInputField`: required/optional input metadata, field type, length constraints, display order and optional validation pattern.

### Persistence
Adds three tables:
- `billers`
- `biller_services`
- `service_input_fields`

Includes unique indexes, restrictive foreign keys, decimal(18,2) amount columns and check constraints enforcing the brief’s 5–10,000 EGP single-payment range. Seeds the three required mock billers (ElectroCo, AquaCo, TopUpNet), one service per biller, and the required meter/account/phone input field metadata.

### Application and API
- Public: `GET /api/catalog/billers`, `GET /api/catalog/services/{serviceId}`.
- Admin: create/update/enable/disable billers and services.
- Admin endpoints require `X-Admin-Key`, configured using environment variable `BillerCatalog__AdminApiKey`. This is a simple local-project gate; it is not a substitute for full user authentication/role authorization in a production deployment.
- Biller and service codes are immutable after creation because they are integration identifiers. Names, descriptions, amount ranges, inquiry mode, input fields and active status can be maintained.

## Files added
- `src/PayLink.Domain/Billers/Biller.cs`
- `src/PayLink.Domain/Billers/BillerServiceItem.cs`
- `src/PayLink.Domain/Billers/ServiceInputField.cs`
- `src/PayLink.Application/Abstractions/IBillerCatalogRepository.cs`
- `src/PayLink.Application/BillerCatalog/BillerCatalogModels.cs`
- `src/PayLink.Application/BillerCatalog/BillerCatalogService.cs`
- `src/PayLink.Infrastructure/Persistence/BillerCatalogRepository.cs`
- `src/PayLink.Api/Endpoints/BillerCatalogEndpoints.cs`
- `tests/PayLink.Tests/BillerCatalogDomainTests.cs`

## Files modified
- `src/PayLink.Infrastructure/Persistence/PayLinkDbContext.cs`
- `src/PayLink.Infrastructure/DependencyInjection.cs`
- `src/PayLink.Api/Program.cs`

## Migration
Do not copy a generated migration from another machine. After applying this patch, generate a migration against the current repository and review it:

```powershell
dotnet build
dotnet test
dotnet ef migrations add AddBillerCatalog --project src/PayLink.Infrastructure/PayLink.Infrastructure.csproj --startup-project src/PayLink.Api/PayLink.Api.csproj --output-dir Persistence/Migrations
```

Review the generated migration before applying it. Then run:

```powershell
dotnet ef database update --project src/PayLink.Infrastructure/PayLink.Infrastructure.csproj --startup-project src/PayLink.Api/PayLink.Api.csproj
```

## Important compatibility note
This patch's `PayLinkDbContext.cs` is based on the latest Accounts & Wallet persistence patch (`TopUp` linked one-to-one to `JournalTransaction`). If the local file contains any later team changes not present in that patch, do not blindly overwrite it; merge the three new DbSets, three new entity configurations and seed data into the local file instead.
