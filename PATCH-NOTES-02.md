# Patch 02 — Accounts & Wallet Application Layer

## Included
- Customer registration use case.
- Wallet balance projection from ledger entries.
- Wallet ledger history projection.
- Simulated-card and agent-cash top-up use case contract.
- Application repository and password-hashing abstractions.
- Application-layer unit tests.

## Important boundaries
- This patch does not add HTTP endpoints or SQL Server repository implementations.
- `IAccountsWalletRepository.AddCustomerAsync` must persist User, CustomerProfile and Wallet atomically.
- `IAccountsWalletRepository.AddTopUpAndJournalAsync` must persist the TopUp and its balanced JournalTransaction atomically.
- A production password hasher must use a vetted password-hashing implementation; never use the fake hasher from tests.
- Phone-number uniqueness must also be enforced by the database unique index to protect against concurrent registrations.
- The history projection currently contains ledger-derived entries; loading journal metadata and paging will be completed with the persistence implementation.

## Apply
Copy only the files in this archive to the same relative paths in the original GitHub working tree. Replace `PayLink.Tests.csproj` with the included version (it adds the Application project reference). Do not replace the whole repository.
