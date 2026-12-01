using Microsoft.EntityFrameworkCore;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Modules.Accounting.Domain;
using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Accounting.Application;

/// <summary>
/// Read-only accounting reports computed from journal lines.
/// Balances are debit - credit.
/// </summary>
public sealed class AccountingReportService : IAccountingReportService
{
    private sealed class StatementRow
    {
        public Guid JournalEntryId { get; init; }
        public DateOnly EntryDate { get; init; }
        public DateTime CreatedAtUtc { get; init; }
        public int LineNumber { get; init; }
        public string SourceType { get; init; } = string.Empty;
        public Guid SourceId { get; init; }
        public string EntryDescription { get; init; } = string.Empty;
        public string? LineDescription { get; init; }
        public decimal Debit { get; init; }
        public decimal Credit { get; init; }
        public bool IsReversal { get; init; }
        public PartyType? PartyType { get; init; }
        public Guid? PartyId { get; init; }
    }

    private readonly StoreXDbContext _dbContext;

    public AccountingReportService(StoreXDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<Result<TrialBalanceResponse>> GetTrialBalanceAsync(
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken = default)
    {
        if (fromDate > toDate)
            return Result<TrialBalanceResponse>.Failure(ReportErrors.Validation(
                "The start date must be on or before the end date."));

        var totals = await (
                from line in _dbContext.JournalLines.AsNoTracking()
                join entry in _dbContext.JournalEntries.AsNoTracking()
                    on line.JournalEntryId equals entry.Id
                where entry.EntryDate <= toDate
                group new { line, entry } by line.AccountId into accountGroup
                select new
                {
                    AccountId = accountGroup.Key,
                    Opening = accountGroup.Sum(item =>
                        item.entry.EntryDate < fromDate
                            ? item.line.Debit - item.line.Credit
                            : 0m),
                    PeriodDebit = accountGroup.Sum(item =>
                        item.entry.EntryDate >= fromDate
                            ? item.line.Debit
                            : 0m),
                    PeriodCredit = accountGroup.Sum(item =>
                        item.entry.EntryDate >= fromDate
                            ? item.line.Credit
                            : 0m)
                })
            .ToListAsync(cancellationToken);

        var accountIds = totals.Select(item => item.AccountId).ToList();

        var accounts = await _dbContext.Accounts
            .AsNoTracking()
            .Where(account => accountIds.Contains(account.Id))
            .ToDictionaryAsync(account => account.Id, cancellationToken);

        var lines = totals
            .Where(item =>
                item.Opening != 0m ||
                item.PeriodDebit != 0m ||
                item.PeriodCredit != 0m)
            .Where(item => accounts.ContainsKey(item.AccountId))
            .Select(item =>
            {
                var account = accounts[item.AccountId];

                return new TrialBalanceLine(
                    account.Id,
                    account.Code,
                    account.Name,
                    account.Type.ToString(),
                    item.Opening,
                    item.PeriodDebit,
                    item.PeriodCredit,
                    item.Opening + item.PeriodDebit - item.PeriodCredit);
            })
            .OrderBy(line => line.Code, StringComparer.Ordinal)
            .ToList();

        var response = new TrialBalanceResponse(
            fromDate,
            toDate,
            lines,
            lines.Sum(line => line.OpeningBalance),
            lines.Sum(line => line.PeriodDebit),
            lines.Sum(line => line.PeriodCredit),
            lines.Sum(line => line.ClosingBalance));

        return Result<TrialBalanceResponse>.Success(response);
    }

    public async Task<Result<AccountStatementResponse>> GetAccountStatementAsync(
        Guid accountId,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken = default)
    {
        if (fromDate > toDate)
            return Result<AccountStatementResponse>.Failure(ReportErrors.Validation(
                "The start date must be on or before the end date."));

        var account = await _dbContext.Accounts
            .AsNoTracking()
            .FirstOrDefaultAsync(
                account => account.Id == accountId,
                cancellationToken);

        if (account is null)
            return Result<AccountStatementResponse>.Failure(AccountErrors.NotFound);

        var openingRows = AccountRows(accountId)
            .Where(row => row.EntryDate < fromDate);

        var openingDebit = await openingRows.SumAsync(
            row => row.Debit, cancellationToken);
        var openingCredit = await openingRows.SumAsync(
            row => row.Credit, cancellationToken);

        var openingBalance = openingDebit - openingCredit;

        var rows = await AccountRows(accountId)
            .Where(row => row.EntryDate >= fromDate && row.EntryDate <= toDate)
            .OrderBy(row => row.EntryDate)
            .ThenBy(row => row.CreatedAtUtc)
            .ThenBy(row => row.JournalEntryId)
            .ThenBy(row => row.LineNumber)
            .ToListAsync(cancellationToken);

        var lines = new List<AccountStatementLine>(rows.Count);
        var runningBalance = openingBalance;

        foreach (var row in rows)
        {
            runningBalance += row.Debit - row.Credit;

            lines.Add(new AccountStatementLine(
                row.JournalEntryId,
                row.EntryDate,
                row.SourceType,
                row.SourceId,
                row.LineDescription ?? row.EntryDescription,
                row.Debit,
                row.Credit,
                runningBalance,
                row.IsReversal,
                row.PartyType?.ToString(),
                row.PartyId));
        }

        var response = new AccountStatementResponse(
            account.Id,
            account.Code,
            account.Name,
            account.Type.ToString(),
            fromDate,
            toDate,
            openingBalance,
            lines,
            runningBalance);

        return Result<AccountStatementResponse>.Success(response);
    }

    private IQueryable<StatementRow> AccountRows(Guid accountId)
    {
        return
            from line in _dbContext.JournalLines.AsNoTracking()
            join entry in _dbContext.JournalEntries.AsNoTracking()
                on line.JournalEntryId equals entry.Id
            where line.AccountId == accountId
            select new StatementRow
            {
                JournalEntryId = entry.Id,
                EntryDate = entry.EntryDate,
                CreatedAtUtc = entry.CreatedAtUtc,
                LineNumber = line.LineNumber,
                SourceType = entry.SourceType,
                SourceId = entry.SourceId,
                EntryDescription = entry.Description,
                LineDescription = line.Description,
                Debit = line.Debit,
                Credit = line.Credit,
                IsReversal = entry.ReversalOfEntryId != null,
                PartyType = line.PartyType,
                PartyId = line.PartyId
            };
    }
}
