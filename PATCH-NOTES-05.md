# Patch 05 — Link TopUp to its Journal

## Files
- `src/PayLink.Domain/Wallet/TopUp.cs`
- `src/PayLink.Infrastructure/Persistence/PayLinkDbContext.cs`
- `src/PayLink.Infrastructure/Persistence/AccountsWalletRepository.cs`

## Change
A TopUp now stores a required `JournalTransactionId` and has a one-to-one foreign-key relationship to its journal. The repository saves the journal first to obtain its generated ID, links the TopUp, and saves the TopUp inside the same explicit database transaction. If either save fails, the transaction is rolled back.

## Migration
The existing `InitialAccountsWallet` migration was generated before this relationship existed. After applying this patch, remove and regenerate that latest migration (it has not been applied to the database):

```powershell
dotnet ef migrations remove --project src/PayLink.Infrastructure/PayLink.Infrastructure.csproj --startup-project src/PayLink.Api/PayLink.Api.csproj
```

Then regenerate it:

```powershell
dotnet ef migrations add InitialAccountsWallet --project src/PayLink.Infrastructure/PayLink.Infrastructure.csproj --startup-project src/PayLink.Api/PayLink.Api.csproj --output-dir Persistence/Migrations
```

Do not run `database update` until the regenerated migration is reviewed.

## Deliberately deferred
`holds.payment_id` remains a unique scalar column without a foreign key because the Payment entity/table is not yet part of this implementation module. Add the foreign key in the Payment module migration when the Payments table is introduced; do not create a placeholder Payments table now.
