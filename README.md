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
- Added **14 new tests** covering:
  - Domain logic (Price creation, closing, and Proposal status transitions).
  - Integration tests for historical price lookups.
  - Integration tests for the full approval flow (Closing old price, opening new price).
- **All tests pass successfully** (Total: 91 tests, 0 failures).

## 🛠️ API Endpoints Added
- `/api/categories`
- `/api/units`
- `/api/items`
- `/api/price-proposals`

## 📌 Note
- The `CatalogSeeder` has been registered and prepared for future demo data. 
- Module boundary tests were updated to allow the Catalog module to use the centralized `StoreXDbContext` via its application services.
