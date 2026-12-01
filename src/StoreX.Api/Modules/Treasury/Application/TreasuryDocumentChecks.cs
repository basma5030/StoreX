using Microsoft.EntityFrameworkCore;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Modules.Organization.Contracts;
using StoreX.Api.Modules.Parties.Contracts;
using StoreX.Api.Modules.Treasury.Domain;
using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Treasury.Application;

/// <summary>Reference checks shared by receipts, payments and cash transfers.</summary>
internal static class TreasuryDocumentChecks
{
    public static async Task<Error?> CheckBranchAsync(
        IBranchLookup branchLookup,
        Guid branchId,
        CancellationToken cancellationToken)
    {
        if (branchId == Guid.Empty)
            return TreasuryErrors.Validation("Branch id is required.");

        var branch = await branchLookup.FindByIdAsync(branchId, cancellationToken);

        if (branch is null)
            return TreasuryErrors.BranchNotFound;

        if (!branch.IsActive)
            return TreasuryErrors.BranchInactive;

        return null;
    }

    public static async Task<Error?> CheckPartyAsync(
        IPartyLookup partyLookup,
        PartyType partyType,
        Guid partyId,
        CancellationToken cancellationToken)
    {
        if (partyId == Guid.Empty)
            return TreasuryErrors.Validation("Customer or supplier id is required.");

        var party = await partyLookup.FindAsync(partyType, partyId, cancellationToken);

        if (party is null)
            return TreasuryErrors.PartyNotFound;

        if (party.IsArchived)
            return TreasuryErrors.PartyArchived;

        if (!party.IsActive)
            return TreasuryErrors.PartyInactive;

        return null;
    }

    // A cashbox must belong to the document's branch when requiredBranchId is given.
    // A bank account is company level, so it has no branch rule.
    public static async Task<Error?> CheckTreasuryAccountAsync(
        StoreXDbContext dbContext,
        TreasuryAccountType type,
        Guid treasuryAccountId,
        Guid? requiredBranchId,
        CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined(type))
            return TreasuryErrors.Validation("Treasury account type is not valid.");

        if (treasuryAccountId == Guid.Empty)
            return TreasuryErrors.Validation("Treasury account id is required.");

        if (type == TreasuryAccountType.Cashbox)
        {
            var cashbox = await dbContext.Cashboxes
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    existing => existing.Id == treasuryAccountId,
                    cancellationToken);

            if (cashbox is null)
                return TreasuryErrors.CashboxNotFound;

            if (!cashbox.IsActive)
                return TreasuryErrors.TreasuryAccountInactive;

            if (requiredBranchId.HasValue && cashbox.BranchId != requiredBranchId.Value)
                return TreasuryErrors.CashboxBranchMismatch;

            return null;
        }

        var bankAccount = await dbContext.BankAccounts
            .AsNoTracking()
            .FirstOrDefaultAsync(
                existing => existing.Id == treasuryAccountId,
                cancellationToken);

        if (bankAccount is null)
            return TreasuryErrors.BankAccountNotFound;

        if (!bankAccount.IsActive)
            return TreasuryErrors.TreasuryAccountInactive;

        return null;
    }

    // The accounting (ledger) account behind a cashbox or a bank account.
    public static async Task<Guid?> GetLedgerAccountIdAsync(
        StoreXDbContext dbContext,
        TreasuryAccountType type,
        Guid treasuryAccountId,
        CancellationToken cancellationToken)
    {
        if (type == TreasuryAccountType.Cashbox)
        {
            return await dbContext.Cashboxes
                .AsNoTracking()
                .Where(existing => existing.Id == treasuryAccountId)
                .Select(existing => (Guid?)existing.AccountId)
                .FirstOrDefaultAsync(cancellationToken);
        }

        return await dbContext.BankAccounts
            .AsNoTracking()
            .Where(existing => existing.Id == treasuryAccountId)
            .Select(existing => (Guid?)existing.AccountId)
            .FirstOrDefaultAsync(cancellationToken);
    }
}
