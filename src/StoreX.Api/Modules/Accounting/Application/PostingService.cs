using Microsoft.EntityFrameworkCore;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Modules.Accounting.Domain;
using StoreX.Api.Modules.Organization.Contracts;
using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Accounting.Application;

/// <summary>
/// Posts journal entries. It only adds the entry to the shared DbContext:
/// the caller owns the transaction and must call SaveChanges once.
/// </summary>
public sealed class PostingService : IPostingService
{
    public const string ReversalSourceType = "JournalReversal";

    private readonly StoreXDbContext _dbContext;
    private readonly IClock _clock;
    private readonly IBranchLookup _branchLookup;

    public PostingService(
        StoreXDbContext dbContext,
        IClock clock,
        IBranchLookup branchLookup)
    {
        _dbContext = dbContext;
        _clock = clock;
        _branchLookup = branchLookup;
    }

    public async Task<Result<Guid>> PostAsync(
        PostJournalEntryRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.Lines is null || request.Lines.Any(line => line is null))
            return Fail(JournalEntryErrors.Validation(
                "A journal entry must have valid lines."));

        // 1) Domain rules first (balanced, two lines, amounts, party...).
        //    A throw-away entry is built only to run those rules.
        try
        {
            _ = new JournalEntry(
                request.BranchId,
                request.EntryDate,
                Guid.NewGuid(),
                request.SourceType,
                request.SourceId,
                request.Description,
                BuildLines(request));
        }
        catch (ArgumentException exception)
        {
            return Fail(JournalEntryErrors.Validation(exception.Message));
        }

        // 2) The branch must exist and be active (Organization contract).
        var branch = await _branchLookup.FindByIdAsync(
            request.BranchId, cancellationToken);

        if (branch is null)
            return Fail(JournalEntryErrors.BranchNotFound(request.BranchId));

        if (!branch.IsActive)
            return Fail(JournalEntryErrors.BranchInactive(branch.Code));

        // 3) The entry date must fall in an open accounting period.
        var (period, periodError) = await FindOpenPeriodAsync(
            request.EntryDate, cancellationToken);

        if (periodError is not null)
            return Fail(periodError);

        // 4) Every account must exist, be active and be postable.
        var accountIds = request.Lines
            .Select(line => line.AccountId)
            .Distinct()
            .ToList();

        var accounts = await _dbContext.Accounts
            .AsNoTracking()
            .Where(account => accountIds.Contains(account.Id))
            .ToDictionaryAsync(account => account.Id, cancellationToken);

        foreach (var accountId in accountIds)
        {
            if (!accounts.TryGetValue(accountId, out var account))
                return Fail(JournalEntryErrors.AccountNotFound(accountId));

            if (!account.IsActive)
                return Fail(JournalEntryErrors.AccountInactive(account.Code));

            if (!account.IsPostable)
                return Fail(JournalEntryErrors.AccountNotPostable(account.Code));
        }

        // 5) One entry per source document.
        var sourceType = request.SourceType.Trim();

        var duplicate =
            _dbContext.JournalEntries.Local.Any(entry =>
                entry.SourceType == sourceType &&
                entry.SourceId == request.SourceId) ||
            await _dbContext.JournalEntries.AnyAsync(
                entry =>
                    entry.SourceType == sourceType &&
                    entry.SourceId == request.SourceId,
                cancellationToken);

        if (duplicate)
            return Fail(JournalEntryErrors.DuplicateSource);

        // 6) Build the real entry and add it. No SaveChanges here.
        var journalEntry = new JournalEntry(
            request.BranchId,
            request.EntryDate,
            period!.Id,
            request.SourceType,
            request.SourceId,
            request.Description,
            BuildLines(request));

        _dbContext.JournalEntries.Add(journalEntry);

        return Result<Guid>.Success(journalEntry.Id);
    }

    public async Task<Result<Guid>> ReverseAsync(
        Guid journalEntryId,
        string reason,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(reason))
            return Fail(JournalEntryErrors.Validation(
                "A reversal reason is required."));

        var trimmedReason = reason.Trim();

        if (trimmedReason.Length > JournalEntry.ReversalReasonMaxLength)
            return Fail(JournalEntryErrors.Validation(
                $"The reversal reason cannot exceed {JournalEntry.ReversalReasonMaxLength} characters."));

        var original = await _dbContext.JournalEntries
            .AsNoTracking()
            .Include(entry => entry.Lines)
            .FirstOrDefaultAsync(
                entry => entry.Id == journalEntryId,
                cancellationToken);

        if (original is null)
            return Fail(JournalEntryErrors.NotFound);

        if (original.ReversalOfEntryId is not null)
            return Fail(JournalEntryErrors.CannotReverseReversal);

        var alreadyReversed =
            _dbContext.JournalEntries.Local.Any(entry =>
                entry.ReversalOfEntryId == journalEntryId) ||
            await _dbContext.JournalEntries.AnyAsync(
                entry => entry.ReversalOfEntryId == journalEntryId,
                cancellationToken);

        if (alreadyReversed)
            return Fail(JournalEntryErrors.AlreadyReversed);

        // The reversal is dated today and must fall in an open period.
        var reversalDate = DateOnly.FromDateTime(_clock.UtcNow);

        var (period, periodError) = await FindOpenPeriodAsync(
            reversalDate, cancellationToken);

        if (periodError is not null)
            return Fail(periodError);

        var reversedLines = original.Lines
            .OrderBy(line => line.LineNumber)
            .Select(line => new JournalLine(
                line.AccountId,
                debit: line.Credit,
                credit: line.Debit,
                line.PartyType,
                line.PartyId,
                line.Description))
            .ToList();

        var description = Truncate(
            $"Reversal of: {original.Description}",
            JournalEntry.DescriptionMaxLength);

        var reversal = new JournalEntry(
            original.BranchId,
            reversalDate,
            period!.Id,
            ReversalSourceType,
            original.Id,
            description,
            reversedLines,
            original.Id,
            trimmedReason);

        _dbContext.JournalEntries.Add(reversal);

        return Result<Guid>.Success(reversal.Id);
    }

    private async Task<(AccountingPeriod? Period, Error? Error)> FindOpenPeriodAsync(
        DateOnly date,
        CancellationToken cancellationToken)
    {
        var period = await _dbContext.AccountingPeriods
            .AsNoTracking()
            .FirstOrDefaultAsync(
                period => period.StartDate <= date && period.EndDate >= date,
                cancellationToken);

        if (period is null)
            return (null, JournalEntryErrors.PeriodNotFound(date));

        if (!period.IsOpen)
            return (null, JournalEntryErrors.PeriodClosed(period.Name));

        return (period, null);
    }

    private static List<JournalLine> BuildLines(PostJournalEntryRequest request)
    {
        return request.Lines
            .Select(line => new JournalLine(
                line.AccountId,
                line.Debit,
                line.Credit,
                line.PartyType,
                line.PartyId,
                line.Description))
            .ToList();
    }

    private static string Truncate(string value, int maxLength)
    {
        return value.Length <= maxLength ? value : value[..maxLength];
    }

    private static Result<Guid> Fail(Error error)
    {
        return Result<Guid>.Failure(error);
    }
}
