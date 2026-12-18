using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Catalog.Contracts;
using StoreX.Api.Modules.Catalog.Domain;
using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Catalog.Application;

public sealed class PriceProposalService : IPriceProposalService
{
    private readonly StoreXDbContext _dbContext;
    private readonly IClock _clock;
    private readonly ICurrentUser _currentUser;

    public PriceProposalService(
        StoreXDbContext dbContext,
        IClock clock,
        ICurrentUser currentUser)
    {
        _dbContext = dbContext;
        _clock = clock;
        _currentUser = currentUser;
    }

    public async Task<Result<PriceProposalResponse>> CreateAsync(
        CreatePriceProposalRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.Lines is null || request.Lines.Count == 0)
            return ValidationFailure("Proposal must have at least one line.");

        if (request.Lines.Any(line => line is null))
            return ValidationFailure("Proposal lines cannot contain null entries.");

        if (request.Lines.Any(line =>
                line.ItemId == Guid.Empty || !CatalogMoney.IsValidAmount(line.ProposedAmount)))
        {
            return ValidationFailure(
                $"Every proposal line must reference an item and have an amount greater than zero, with at most two decimal places and a maximum of {CatalogMoney.MaximumAmount}.");
        }

        if (request.Lines.GroupBy(line => line.ItemId).Any(group => group.Count() > 1))
            return ValidationFailure(
                "Duplicate items are not allowed in the same proposal.");

        var itemIds = request.Lines.Select(line => line.ItemId).ToList();
        var items = await _dbContext.Items
            .Where(item => itemIds.Contains(item.Id))
            .ToDictionaryAsync(item => item.Id, cancellationToken);

        foreach (var line in request.Lines)
        {
            if (!items.ContainsKey(line.ItemId))
                return ValidationFailure(
                    $"Item with ID {line.ItemId} was not found.");
        }

        // Capture the current price identity when the proposal is created.
        // Approval must fail if another price has replaced this baseline.
        var expectedCurrentPrices = await _dbContext.Prices
            .Where(price => itemIds.Contains(price.ItemId) && price.ValidToUtc == null)
            .ToDictionaryAsync(price => price.ItemId, cancellationToken);

        var proposal = new PriceProposal();
        foreach (var line in request.Lines)
        {
            expectedCurrentPrices.TryGetValue(line.ItemId, out var expectedCurrentPrice);
            proposal.AddLine(
                line.ItemId,
                line.ProposedAmount,
                expectedCurrentPrice?.Id);
        }

        _dbContext.PriceProposals.Add(proposal);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<PriceProposalResponse>.Success(ToResponse(proposal));
    }

    public async Task<PagedResult<PriceProposalResponse>> GetAllAsync(
        PagedRequest request,
        CancellationToken cancellationToken = default)
    {
        var query = _dbContext.PriceProposals
            .Include(proposal => proposal.Lines)
            .AsNoTracking()
            .OrderByDescending(proposal => proposal.CreatedAtUtc);

        var totalCount = await query.CountAsync(cancellationToken);
        var proposals = await query
            .Skip(request.Skip)
            .Take(request.SafePageSize)
            .ToListAsync(cancellationToken);

        return new PagedResult<PriceProposalResponse>(
            proposals.Select(ToResponse).ToList(),
            request.SafePageNumber,
            request.SafePageSize,
            totalCount);
    }

    public async Task<Result<PriceProposalResponse>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var proposal = await _dbContext.PriceProposals
            .Include(proposal => proposal.Lines)
            .AsNoTracking()
            .FirstOrDefaultAsync(proposal => proposal.Id == id, cancellationToken);

        if (proposal is null)
            return Result<PriceProposalResponse>.Failure(PriceProposalErrors.NotFound);

        return Result<PriceProposalResponse>.Success(ToResponse(proposal));
    }

    public async Task<Result<PriceProposalResponse>> ApproveAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var proposal = await _dbContext.PriceProposals
            .Include(proposal => proposal.Lines)
            .FirstOrDefaultAsync(proposal => proposal.Id == id, cancellationToken);

        if (proposal is null)
            return Result<PriceProposalResponse>.Failure(PriceProposalErrors.NotFound);

        if (IsCreatedByCurrentUser(proposal))
        {
            return Result<PriceProposalResponse>.Failure(PriceProposalErrors.SelfApproval);
        }

        try
        {
            var itemIds = proposal.Lines.Select(line => line.ItemId).ToArray();
            var currentPrices = await _dbContext.Prices
                .Where(price => itemIds.Contains(price.ItemId) && price.ValidToUtc == null)
                .ToListAsync(cancellationToken);

            // Compare price identities, not timestamps: timestamps can be equal
            // (or have insufficient precision) even when a newer proposal replaced a price.
            var currentPricesByItem = currentPrices.ToDictionary(price => price.ItemId);
            var hasStaleLine = proposal.Lines.Any(line =>
            {
                var hasCurrentPrice = currentPricesByItem.TryGetValue(
                    line.ItemId,
                    out var currentPrice);

                return hasCurrentPrice
                    ? line.ExpectedCurrentPriceId != currentPrice!.Id
                    : line.ExpectedCurrentPriceId.HasValue;
            });

            if (hasStaleLine)
            {
                return Result<PriceProposalResponse>.Failure(
                    PriceProposalErrors.Concurrency);
            }

            var now = _clock.UtcNow;
            if (currentPrices.Any(price => price.ValidFromUtc >= now))
            {
                return Result<PriceProposalResponse>.Failure(
                    PriceProposalErrors.PriceStartsAfterApproval);
            }

            proposal.Approve();

            foreach (var line in proposal.Lines)
            {
                if (currentPricesByItem.TryGetValue(line.ItemId, out var currentPrice))
                    currentPrice.Close(now);

                _dbContext.Prices.Add(new Price(line.ItemId, line.ProposedAmount, now));
                line.Approve();
            }

            await _dbContext.SaveChangesAsync(cancellationToken);
            return Result<PriceProposalResponse>.Success(ToResponse(proposal));
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result<PriceProposalResponse>.Failure(PriceProposalErrors.Concurrency);
        }
        catch (DbUpdateException ex) when (IsUniquePriceViolation(ex))
        {
            return Result<PriceProposalResponse>.Failure(PriceProposalErrors.Concurrency);
        }
        catch (InvalidOperationException ex)
        {
            return Result<PriceProposalResponse>.Failure(
                PriceProposalErrors.InvalidState(ex.Message));
        }
    }

    public async Task<Result<PriceProposalResponse>> RejectAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var proposal = await _dbContext.PriceProposals
            .Include(proposal => proposal.Lines)
            .FirstOrDefaultAsync(proposal => proposal.Id == id, cancellationToken);

        if (proposal is null)
            return Result<PriceProposalResponse>.Failure(PriceProposalErrors.NotFound);

        try
        {
            proposal.Reject();
            await _dbContext.SaveChangesAsync(cancellationToken);
            return Result<PriceProposalResponse>.Success(ToResponse(proposal));
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result<PriceProposalResponse>.Failure(PriceProposalErrors.Concurrency);
        }
        catch (InvalidOperationException ex)
        {
            return Result<PriceProposalResponse>.Failure(
                PriceProposalErrors.InvalidState(ex.Message));
        }
    }

    public async Task<Result<PriceProposalResponse>> CancelAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var proposal = await _dbContext.PriceProposals
            .Include(p => p.Lines)
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

        if (proposal is null)
            return Result<PriceProposalResponse>.Failure(PriceProposalErrors.NotFound);

        try
        {
            proposal.Cancel();
            await _dbContext.SaveChangesAsync(cancellationToken);
            return Result<PriceProposalResponse>.Success(ToResponse(proposal));
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result<PriceProposalResponse>.Failure(PriceProposalErrors.Concurrency);
        }
        catch (InvalidOperationException ex)
        {
            return Result<PriceProposalResponse>.Failure(
                PriceProposalErrors.InvalidState(ex.Message));
        }
    }

    private static Result<PriceProposalResponse> ValidationFailure(string description)
    {
        return Result<PriceProposalResponse>.Failure(
            PriceProposalErrors.Validation(description));
    }

    private bool IsCreatedByCurrentUser(PriceProposal proposal)
    {
        if (_currentUser.UserId is not Guid currentUserId ||
            string.IsNullOrWhiteSpace(proposal.CreatedBy))
        {
            return false;
        }

        return Guid.TryParse(proposal.CreatedBy, out var creatorId) &&
               creatorId == currentUserId;
    }

    private static bool IsUniquePriceViolation(DbUpdateException exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is SqlException sqlException &&
                (sqlException.Number == 2601 || sqlException.Number == 2627))
            {
                return true;
            }
        }

        return false;
    }

    private static PriceProposalResponse ToResponse(PriceProposal proposal)
    {
        var lines = proposal.Lines.Select(line => new PriceProposalLineResponse(
            line.Id, line.ItemId, line.ProposedAmount, line.IsApproved)).ToList();

        return new PriceProposalResponse(
            proposal.Id,
            proposal.Status.ToString(),
            lines,
            proposal.CreatedAtUtc);
    }
}
