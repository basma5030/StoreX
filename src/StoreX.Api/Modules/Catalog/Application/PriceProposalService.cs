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

    public PriceProposalService(StoreXDbContext dbContext, IClock clock)
    {
        _dbContext = dbContext;
        _clock = clock;
    }

    public async Task<Result<PriceProposalResponse>> CreateAsync(
        CreatePriceProposalRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.Lines == null || !request.Lines.Any())
            return Result<PriceProposalResponse>.Failure(new Error("Catalog.PriceProposal.Validation", "Proposal must have at least one line."));

        
        if (request.Lines.GroupBy(l => l.ItemId).Any(g => g.Count() > 1))
            return Result<PriceProposalResponse>.Failure(new Error("Catalog.PriceProposal.Validation", "Duplicate items are not allowed in the same proposal."));

        var itemIds = request.Lines.Select(l => l.ItemId).ToList();
        var items = await _dbContext.Items
            .Where(i => itemIds.Contains(i.Id))
            .ToDictionaryAsync(i => i.Id, cancellationToken);

        
        foreach (var line in request.Lines)
        {
            if (!items.TryGetValue(line.ItemId, out var item))
                return Result<PriceProposalResponse>.Failure(new Error("Catalog.PriceProposal.Validation", $"Item with ID {line.ItemId} was not found."));

            if (!item.IsActive)
                return Result<PriceProposalResponse>.Failure(new Error("Catalog.PriceProposal.Validation", $"Item {item.Code} is inactive."));
        }

        var proposal = new PriceProposal();
        foreach (var line in request.Lines)
        {
            proposal.AddLine(line.ItemId, line.ProposedAmount);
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
            .Include(p => p.Lines)
            .AsNoTracking()
            .OrderByDescending(p => p.CreatedAtUtc);

        var totalCount = await query.CountAsync(cancellationToken);

        var proposals = await query
            .Skip(request.Skip)
            .Take(request.SafePageSize)
            .ToListAsync(cancellationToken);

        var items = proposals.Select(ToResponse).ToList();

        return new PagedResult<PriceProposalResponse>(
            items,
            request.SafePageNumber,
            request.SafePageSize,
            totalCount);
    }

    public async Task<Result<PriceProposalResponse>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var proposal = await _dbContext.PriceProposals
            .Include(p => p.Lines)
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

        if (proposal is null)
            return Result<PriceProposalResponse>.Failure(new Error("Catalog.PriceProposal.Validation", "Proposal not found."));

        return Result<PriceProposalResponse>.Success(ToResponse(proposal));
    }

    public async Task<Result<PriceProposalResponse>> ApproveAsync(
    Guid id,
    CancellationToken cancellationToken = default)
    {
        var proposal = await _dbContext.PriceProposals
            .Include(p => p.Lines)
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

        if (proposal is null)
            return Result<PriceProposalResponse>.Failure(new Error("Catalog.PriceProposal.NotFound", "Proposal not found."));

        try
        {
            proposal.Approve();

            var now = _clock.UtcNow;

            foreach (var line in proposal.Lines)
            {
                
                var currentPrice = await _dbContext.Prices
                    .Where(p => p.ItemId == line.ItemId && p.ValidToUtc == null)
                    .OrderByDescending(p => p.ValidFromUtc)
                    .FirstOrDefaultAsync(cancellationToken);

                
                if (currentPrice is not null)
                {
                    currentPrice.Close(now);
                }

                
                var newPrice = new Price(line.ItemId, line.ProposedAmount, now);
                _dbContext.Prices.Add(newPrice);

               
                line.Approve();
            }

            await _dbContext.SaveChangesAsync(cancellationToken);

            return Result<PriceProposalResponse>.Success(ToResponse(proposal));
        }
        catch (DbUpdateConcurrencyException)
        {
         
            return Result<PriceProposalResponse>.Failure(new Error("Catalog.PriceProposal.Concurrency", "The proposal was modified by another user. Please refresh and try again."));
        }
        catch (InvalidOperationException ex)
        {
            return Result<PriceProposalResponse>.Failure(new Error("Catalog.PriceProposal.Validation", ex.Message));
        }
    }

    public async Task<Result<PriceProposalResponse>> RejectAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var proposal = await _dbContext.PriceProposals
            .Include(p => p.Lines)
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

        if (proposal is null)
            return Result<PriceProposalResponse>.Failure(new Error("Catalog.PriceProposal.NotFound", "Proposal not found."));

        try
        {
            proposal.Reject();
            await _dbContext.SaveChangesAsync(cancellationToken);

            return Result<PriceProposalResponse>.Success(ToResponse(proposal));
        }
        catch (InvalidOperationException ex)
        {
            return Result<PriceProposalResponse>.Failure(new Error("Catalog.PriceProposal.Validation", ex.Message));
        }
    }


    private static PriceProposalResponse ToResponse(PriceProposal proposal)
    {
        var lines = proposal.Lines.Select(l => new PriceProposalLineResponse(
            l.Id, l.ItemId, l.ProposedAmount, l.IsApproved)).ToList();

        return new PriceProposalResponse(
            proposal.Id,
            proposal.Status.ToString(),
            lines,
            proposal.CreatedAtUtc);
    }
}
