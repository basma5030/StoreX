# Catalog Module Implementation

This module handles the core catalog operations including Categories, Units, Items, Pricing, and Price Proposals.

## 🚀 Key Features Implemented
- **Categories & Units:** Full CRUD operations with unique code normalization and soft-delete support.
- **Items:** CRUD operations with strict validation to ensure categories and units exist before creating an item.
- **Price Management:** Complete price history tracking.
- **Price Proposals:** Workflow for creating, approving, and rejecting price change requests.
- **Cross-Module Contracts:** Exposed `IItemLookup` and `IPriceService` for other modules (e.g., Sales) to consume without accessing internal Catalog logic.

## ⚙️ Business Rules & Constraints Applied
- **Price History:** No updates to old prices; a new price record is created, and the old one is closed.
- **No Overlapping Prices:** Enforced `ValidFromUtc` (Inclusive) and `ValidToUtc` (Exclusive) logic to ensure no two active prices exist for the same item at the same time.
- **Proposal Validation:** Prevented duplicate items within the same proposal.
- **Concurrency Control:** Implemented `RowVersion` in `PriceProposal` to prevent double-approval race conditions.
- **Database Constraints:** Applied `decimal(18,2)` for prices and unique indexes for codes and proposal lines.

## 🛡️ Testing
- Added integration and domain tests for Catalog workflows, validation, authorization, soft deletion, price history, and price proposal state transitions.
- Run the complete solution test suite using the commands below; the test count may change as the solution evolves.

## 🛠️ API Endpoints Added
- `/api/categories`
- `/api/units`
- `/api/items`
- `/api/price-proposals`
- `POST /api/price-proposals/{id}/cancel`

## 📌 Note
- The `CatalogSeeder` has been registered and prepared for future demo data.
- Module boundary tests were updated to allow the Catalog module to use the centralized `StoreXDbContext` via its application services.

## Additional Business Rules
- Categories and Units use soft deletion; Active/Inactive status is not part of their current lifecycle.
- Items use soft deletion and cannot be archived while price or price-proposal history references them.
- An item's unit cannot be changed after price or price-proposal history exists, preserving the unit of measure used by historical records.
- Price proposals can be cancelled only while they are pending.
- Catalog permissions are defined by the Catalog module and registered centrally by the application.
- Database schema changes are coordinated through the shared `StoreXDbContext` migrations; modules must not create independent migrations.

## Development and Validation

Build and test the solution with:

```powershell
dotnet build .\StoreX.sln --configuration Release
dotnet test .\StoreX.sln --configuration Release
```
