using Microsoft.EntityFrameworkCore;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Accounting.Contracts;

namespace StoreX.Api.Modules.Accounting.Application;

/// <summary>
/// Read-only party balances and statements computed from journal lines
/// that carry a PartyType and PartyId.
/// Balance = total debit - total credit.
/// </summary>
public sealed class PartyLedgerQuery : IPartyLedgerQuery
{
    private sealed class LedgerRow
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
    }

    private readonly StoreXDbContext _dbContext;

    public PartyLedgerQuery(StoreXDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<PartyBalanceResponse> GetBalanceAsync(
        PartyType partyType,
        Guid partyId,
        DateOnly asOfDate,
        CancellationToken cancellationToken = default)
    {
        ValidateParty(partyType, partyId);

        var rows = PartyRows(partyType, partyId)
            .Where(row => row.EntryDate <= asOfDate);

        var (totalDebit, totalCredit) = await SumAsync(rows, cancellationToken);

        return new PartyBalanceResponse(
            partyType,
            partyId,
            asOfDate,
            totalDebit,
            totalCredit,
            totalDebit - totalCredit);
    }

    public async Task<PartyStatementResponse> GetStatementAsync(
        PartyType partyType,
        Guid partyId,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken = default)
    {
        ValidateParty(partyType, partyId);

        if (fromDate > toDate)
            throw new ArgumentException(
                "The statement start date must be on or before its end date.",
                nameof(fromDate));

        var openingRows = PartyRows(partyType, partyId)
            .Where(row => row.EntryDate < fromDate);

        var (openingDebit, openingCredit) =
            await SumAsync(openingRows, cancellationToken);

        var openingBalance = openingDebit - openingCredit;

        var rows = await PartyRows(partyType, partyId)
            .Where(row => row.EntryDate >= fromDate && row.EntryDate <= toDate)
            .OrderBy(row => row.EntryDate)
            .ThenBy(row => row.CreatedAtUtc)
            .ThenBy(row => row.JournalEntryId)
            .ThenBy(row => row.LineNumber)
            .ToListAsync(cancellationToken);

        var lines = new List<PartyStatementLine>(rows.Count);
        var runningBalance = openingBalance;

        foreach (var row in rows)
        {
            runningBalance += row.Debit - row.Credit;

            lines.Add(new PartyStatementLine(
                row.JournalEntryId,
                row.EntryDate,
                row.SourceType,
                row.SourceId,
                row.LineDescription ?? row.EntryDescription,
                row.Debit,
                row.Credit,
                runningBalance,
                row.IsReversal));
        }

        return new PartyStatementResponse(
            partyType,
            partyId,
            fromDate,
            toDate,
            openingBalance,
            lines,
            runningBalance);
    }

    private IQueryable<LedgerRow> PartyRows(PartyType partyType, Guid partyId)
    {
        return
            from line in _dbContext.JournalLines.AsNoTracking()
            join entry in _dbContext.JournalEntries.AsNoTracking()
                on line.JournalEntryId equals entry.Id
            where line.PartyType == partyType && line.PartyId == partyId
            select new LedgerRow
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
                IsReversal = entry.ReversalOfEntryId != null
            };
    }

    private static async Task<(decimal Debit, decimal Credit)> SumAsync(
        IQueryable<LedgerRow> rows,
        CancellationToken cancellationToken)
    {
        var debit = await rows.SumAsync(row => row.Debit, cancellationToken);
        var credit = await rows.SumAsync(row => row.Credit, cancellationToken);

        return (debit, credit);
    }

    private static void ValidateParty(PartyType partyType, Guid partyId)
    {
        if (!Enum.IsDefined(partyType))
            throw new ArgumentException(
                "The party type is not valid.", nameof(partyType));

        if (partyId == Guid.Empty)
            throw new ArgumentException(
                "The party id cannot be empty.", nameof(partyId));
    }
}
