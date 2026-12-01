# Accounting, Parties and Treasury: Agreements

Status: agreements for the three modules. Items marked "provisional" stay
until company data and the accountant's approval arrive.

## 1. Scope

- Accounting (`accounting` schema), Parties (`parties` schema), and Treasury
  (`treasury` schema, built after the other two).
- Treasury has no PaymentMethod entity in the first phase. Receipts and
  payments post directly to a cashbox or a bank account.
- None of the three modules depends on Catalog in this phase.

## 2. Party identity

- Customers and suppliers are separate entities in the Parties module.
  There is no single Party table.
- `PartyType` is a shared enum: `Customer = 1`, `Supplier = 2`. It lives in
  `StoreX.Api.Modules.Accounting.Contracts`.
- `PartyId` is the `Id` (Guid) of the Customer or Supplier row in Parties.
- `PartyType` and `PartyId` always travel together. A party is never
  identified by `PartyId` alone.
- Accounting does not validate parties. The caller validates the party
  through `IPartyLookup` before posting.
- Accounting never reads Parties tables. Party balances are computed from
  journal lines through `IPartyLedgerQuery`.

## 3. Transaction boundary

- The caller owns the transaction and calls `SaveChangesAsync` exactly once.
- `IPostingService` adds the journal entry to the same scoped
  `StoreXDbContext` and never calls `SaveChangesAsync` itself.
- Result: a business record (for example a receipt) and its journal entry
  are saved together or not at all.
- If posting returns a failure result, the caller must not save.

## 4. Allowed dependency direction

- Accounting.Contracts: `IPostingService`, `IAccountLookup`,
  `IAccountingPeriodLookup`, `IPartyLedgerQuery`, `IAccountBalanceQuery`,
  `PartyType`, `SystemAccountKeys`.
- Parties.Contracts: `IPartyLookup`.
- Organization.Contracts: `IBranchLookup`.
- Accounting -> Organization (branch validation).
- Parties -> Accounting (`PartyType`, balances and statements).
- Treasury -> Accounting, Parties, Organization (through their Contracts).
- No cycles.

## 5. System account keys (provisional)

| Key | Meaning |
|---|---|
| Cash | Cash on hand |
| Bank | Bank accounts |
| Receivables | Customers' balances |
| Payables | Suppliers' balances |
| Sales | Sales revenue |
| SalesReturns | Sales returns |
| Purchases | Purchases |
| PurchaseReturns | Purchase returns |
| Inventory | Inventory |
| CostOfGoodsSold | Cost of goods sold |

## 6. Business assumptions (provisional, editable from the UI later)

- Customers and suppliers are separate.
- Credit limit 0 means cash only. In this phase it is a stored field only,
  with no enforcement.
- One cashbox per branch, and one or more company bank accounts. Each cashbox
  and each bank account has its own accounting account.

## 7. Database changes

- The migration `AddAccountingPartiesTreasury` is generated in the feature
  branch and included in the PR, as requested by the team lead. It creates
  only new tables: the existing tables are untouched.
- The model snapshot is shared. If another branch also adds a migration, the
  branch that merges later gets a snapshot conflict. The usual fix is to remove
  that branch's migration, merge `main`, and add the migration again.
- Each PR that introduces entities lists, in its description:
  - the new entities and their schema and table names,
  - the DbSet properties added to `StoreXDbContext`,
  - the relationships, indexes, and constraints.
- Tests that need a real SQL Server (unique indexes, constraints, concurrency)
  run against the `StoreX_IntegrationTests` database when the environment
  variable `STOREX_SQLSERVER_TEST_CONNECTION` is set.

## 8. Open points

- Permission codes for `accounting.*`, `parties.*`, and `treasury.*` with
  the Identity owner. Until then the endpoints are not protected.
- Whether the ledger account of a cashbox or bank account must be an Asset
  account. It is not checked today.
- Whether document numbers should come from a SQL sequence instead of the
  last number plus retry.
