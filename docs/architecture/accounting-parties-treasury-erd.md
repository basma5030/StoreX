# Accounting, Parties and Treasury: ERD

Status: final for this PR. It matches the migration
`AddAccountingPartiesTreasury` and the model snapshot.

## Conventions

- Every entity has a Guid `Id`. All entities inherit `AuditableEntity`
  (`CreatedAtUtc`, `CreatedBy`, `UpdatedAtUtc`, `UpdatedBy`) except
  `JournalLine`, which has no audit columns.
- Money columns use `decimal(18,2)`.
- Cross-module references (`BranchId`, `PartyId`, `AccountId` in Treasury,
  `JournalEntryId` in Treasury) are plain Guid columns with no foreign key.
  They are validated through Contracts. Treasury has no foreign keys at all.
  Accounting has foreign keys only between its own tables (all
  `ON DELETE RESTRICT`).
- `RowVersion` exists on `Accounts`, `AccountingPeriods`, `Receipts`,
  `Payments` and `CashTransfers`. A stale value returns HTTP 409. Parties,
  cashboxes and bank accounts have no `RowVersion`.
- Enum storage: `Account.Type`, `AccountingPeriod.Status` and
  `JournalLine.PartyType` are stored as strings (`nvarchar(20)`). Treasury
  `Status` and `TreasuryAccountType` are stored as integers.
- Posted journal entries are immutable (no update path in the code).
- No currency column: a single currency is assumed.

## 1. Accounting (schema `accounting`)

```mermaid
erDiagram
    ACCOUNT {
        guid Id PK
        string Code UK "max 20"
        string Name "max 150"
        string Type "Asset, Liability, Equity, Revenue, Expense"
        guid ParentId FK "nullable"
        bool IsPostable
        bool IsActive
        string SystemKey UK "nullable, max 50"
        bytes RowVersion
    }
    ACCOUNTING_PERIOD {
        guid Id PK
        string Name "max 100"
        date StartDate
        date EndDate
        string Status "Open, Closed"
        datetime ClosedAtUtc "nullable"
        string ClosedBy "nullable"
        bytes RowVersion
    }
    JOURNAL_ENTRY {
        guid Id PK
        guid BranchId "no FK"
        date EntryDate
        guid AccountingPeriodId FK
        string SourceType "max 100"
        guid SourceId
        string Description "max 500"
        guid ReversalOfEntryId FK "nullable, unique"
        string ReversalReason "nullable, max 500"
    }
    JOURNAL_LINE {
        guid Id PK
        guid JournalEntryId FK
        int LineNumber
        guid AccountId FK
        decimal Debit
        decimal Credit
        string PartyType "nullable"
        guid PartyId "nullable, no FK"
        string Description "nullable, max 500"
    }
    ACCOUNT |o--o{ ACCOUNT : "parent of"
    ACCOUNT ||--o{ JOURNAL_LINE : "is posted to"
    ACCOUNTING_PERIOD ||--o{ JOURNAL_ENTRY : "contains"
    JOURNAL_ENTRY ||--|{ JOURNAL_LINE : "has"
    JOURNAL_ENTRY |o--o| JOURNAL_ENTRY : "is reversed by"
```

Enforced by the database:

- Account: unique `Code`. Unique `SystemKey` where not null. Index on
  `ParentId`.
- AccountingPeriod: index on (`StartDate`, `EndDate`).
- JournalEntry: unique (`SourceType`, `SourceId`). Unique `ReversalOfEntryId`
  where not null (an entry is reversed at most once). Indexes on
  `AccountingPeriodId`, `BranchId`, `EntryDate`.
- JournalLine: unique (`JournalEntryId`, `LineNumber`). Index on `AccountId`.
  Index on (`PartyType`, `PartyId`) where `PartyId` is not null.

Enforced by the code (no database check constraint):

- Only postable, active accounts accept journal lines.
- `StartDate <= EndDate`. Periods must not overlap. A closed period rejects
  posting.
- An entry is balanced (total debit equals total credit) and has at least two
  lines. Each line has `Debit >= 0` and `Credit >= 0`, and exactly one of them
  is greater than zero. `PartyType` and `PartyId` are both null or both set.

## 2. Parties (schema `parties`)

```mermaid
erDiagram
    CUSTOMER {
        guid Id PK
        string Code UK "max 30"
        string Name "max 200"
        string Phone "nullable, max 30"
        string Email "nullable, max 200"
        string Address "nullable, max 300"
        string TaxNumber "nullable, max 50"
        decimal CreditLimit "0 means cash only"
        string Notes "nullable, max 1000"
        bool IsActive
        bool IsArchived
    }
    SUPPLIER {
        guid Id PK
        string Code UK "max 30"
        string Name "max 200"
        string Phone "nullable, max 30"
        string Email "nullable, max 200"
        string Address "nullable, max 300"
        string TaxNumber "nullable, max 50"
        decimal CreditLimit "0 means cash only"
        string Notes "nullable, max 1000"
        bool IsActive
        bool IsArchived
    }
```

- Unique `Code` per table. Index on `Name` for search.
- `CreditLimit >= 0` is checked by the code. It is stored only, with no
  enforcement in this phase.
- Archived parties stay in the database because journal lines refer to them.

## 3. Treasury (schema `treasury`)

```mermaid
erDiagram
    CASHBOX {
        guid Id PK
        string Code UK "max 30"
        string Name "max 150"
        guid BranchId UK "no FK, one cashbox per branch"
        guid AccountId "no FK, accounting account, never changes"
        bool IsActive
    }
    BANK_ACCOUNT {
        guid Id PK
        string Code UK "max 30"
        string Name "max 150"
        string BankName "max 150"
        string AccountNumber "max 50"
        guid AccountId "no FK, accounting account, never changes"
        bool IsActive
    }
    RECEIPT {
        guid Id PK
        string Number UK "RCT-000001"
        guid BranchId "no FK"
        date Date
        int TreasuryAccountType "1 Cashbox, 2 BankAccount"
        guid TreasuryAccountId "no FK"
        guid CustomerId "no FK"
        decimal Amount
        string Description "nullable, max 500"
        int Status "1 Draft, 2 Confirmed, 3 Reversed"
        guid JournalEntryId UK "nullable, no FK"
        datetime ConfirmedAtUtc "nullable"
        guid ReversalJournalEntryId UK "nullable, no FK"
        datetime ReversedAtUtc "nullable"
        string ReversalReason "nullable, max 500"
        bytes RowVersion
    }
    PAYMENT {
        guid Id PK
        string Number UK "PAY-000001"
        guid BranchId "no FK"
        date Date
        int TreasuryAccountType "1 Cashbox, 2 BankAccount"
        guid TreasuryAccountId "no FK"
        guid SupplierId "no FK"
        decimal Amount
        string Description "nullable, max 500"
        int Status "1 Draft, 2 Confirmed, 3 Reversed"
        guid JournalEntryId UK "nullable, no FK"
        datetime ConfirmedAtUtc "nullable"
        guid ReversalJournalEntryId UK "nullable, no FK"
        datetime ReversedAtUtc "nullable"
        string ReversalReason "nullable, max 500"
        bytes RowVersion
    }
    CASH_TRANSFER {
        guid Id PK
        string Number UK "TRF-000001"
        date Date
        guid FromCashboxId "no FK"
        guid ToCashboxId "no FK"
        decimal Amount
        string Description "nullable, max 500"
        int Status "1 Draft, 2 Confirmed, 3 Reversed"
        guid JournalEntryId UK "nullable, no FK"
        datetime ConfirmedAtUtc "nullable"
        guid ReversalJournalEntryId UK "nullable, no FK"
        datetime ReversedAtUtc "nullable"
        string ReversalReason "nullable, max 500"
        bytes RowVersion
    }
```

The tables have no foreign keys. The links are logical (see section 4).

Enforced by the database:

- Unique `Code` on cashboxes and bank accounts. Unique `BranchId` on cashboxes.
- Unique `Number` on receipts, payments and cash transfers.
- Filtered unique indexes on `JournalEntryId` and `ReversalJournalEntryId`
  (non-null values only), so a journal entry belongs to one document.
- Indexes: `Date` and `Status` on every document table; `BranchId`,
  (`TreasuryAccountType`, `TreasuryAccountId`) on receipts and payments;
  `CustomerId` on receipts; `SupplierId` on payments; `FromCashboxId` and
  `ToCashboxId` on cash transfers; `AccountId` on cashboxes and bank accounts.

Enforced by the code:

- `Amount > 0` with at most two decimals.
- Only a draft can be edited or deleted. Draft -> Confirmed -> Reversed.
  Confirm and reverse each save the document and its journal entry in one
  `SaveChangesAsync`.
- A cash transfer needs two different cashboxes. Its branch is the branch of
  the source cashbox.
- A receipt or payment on a cashbox uses the cashbox branch. A cashbox or bank
  account must be active to be used.
- No PaymentMethod entity in this phase. No overdraft check.

## 4. Logical references (no foreign keys)

| From | Column | Refers to | Validated through |
|---|---|---|---|
| Accounting JournalEntry | BranchId | organization Branches | IBranchLookup |
| Accounting JournalLine | PartyType, PartyId | parties Customers or Suppliers | IPartyLookup (by the caller) |
| Treasury Cashbox | BranchId | organization Branches | IBranchLookup |
| Treasury Cashbox, BankAccount | AccountId | accounting Accounts | IAccountLookup |
| Treasury Receipt, Payment | BranchId | organization Branches | IBranchLookup |
| Treasury Receipt | CustomerId | parties Customers | IPartyLookup |
| Treasury Payment | SupplierId | parties Suppliers | IPartyLookup |
| Treasury Receipt, Payment | TreasuryAccountType, TreasuryAccountId | treasury Cashboxes or BankAccounts | Treasury services |
| Treasury CashTransfer | FromCashboxId, ToCashboxId | treasury Cashboxes | Treasury services |
| Treasury documents | JournalEntryId, ReversalJournalEntryId | accounting JournalEntries | IPostingService |

## 5. Decisions and open points

- Decided: each cashbox and each bank account has its own accounting account
  (`AccountId`), chosen when it is created. It is not checked to be an Asset
  account because `IAccountLookup` does not return the account type.
- Decided: Treasury document numbers (`RCT-`, `PAY-`, `TRF-` + 6 digits) are
  generated from the last number, with up to 3 retries on a unique-index
  conflict. A SQL sequence could replace this.
- Deferred: a user-facing journal entry number.
- Deferred: permission codes for `accounting.*`, `parties.*` and `treasury.*`
  with the Identity owner.
