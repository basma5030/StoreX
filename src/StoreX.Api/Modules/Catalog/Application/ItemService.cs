using Microsoft.EntityFrameworkCore;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Catalog.Contracts;
using StoreX.Api.Modules.Catalog.Domain;
using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Catalog.Application;

public sealed class ItemService : IItemService, IItemLookup
{
    private readonly StoreXDbContext _dbContext;

    public ItemService(StoreXDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<Result<ItemResponse>> CreateAsync(
        CreateItemRequest request,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            return ValidationFailure<ItemResponse>("Item name is required.");

        var normalizedName = request.Name.Trim();

        if (normalizedName.Length > 200)
            return ValidationFailure<ItemResponse>("Item name cannot exceed 200 characters.");

        if (string.IsNullOrWhiteSpace(request.Code))
            return ValidationFailure<ItemResponse>("Item code is required.");

        var normalizedCode = request.Code.Trim().ToUpperInvariant();

        if (normalizedCode.Length > 50)
            return ValidationFailure<ItemResponse>("Item code cannot exceed 50 characters.");

        var exists = await _dbContext.Items
            .IgnoreQueryFilters()
            .AnyAsync(i => i.Code == normalizedCode, cancellationToken);

        if (exists)
            return Result<ItemResponse>.Failure(ItemErrors.DuplicateCode);

        var categoryExists = await _dbContext.Categories
            .AnyAsync(c => c.Id == request.CategoryId, cancellationToken);

        if (!categoryExists)
            return ValidationFailure<ItemResponse>("Category not found.");

        var unitExists = await _dbContext.Units
            .AnyAsync(u => u.Id == request.UnitId, cancellationToken);

        if (!unitExists)
            return ValidationFailure<ItemResponse>("Unit not found.");

        var item = new Item(normalizedCode, normalizedName, request.CategoryId, request.UnitId);

        _dbContext.Items.Add(item);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<ItemResponse>.Success(ToResponse(item));
    }

    public async Task<PagedResult<ItemResponse>> GetAllAsync(
        PagedRequest request,
        CancellationToken cancellationToken = default)
    {
        var query = _dbContext.Items
            .AsNoTracking()
            .OrderBy(i => i.Code);

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            .Skip(request.Skip)
            .Take(request.SafePageSize)
            .ToListAsync(cancellationToken);

        var responseItems = items.Select(ToResponse).ToList();

        return new PagedResult<ItemResponse>(
            responseItems,
            request.SafePageNumber,
            request.SafePageSize,
            totalCount);
    }

    public async Task<Result<ItemResponse>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var item = await _dbContext.Items
            .AsNoTracking()
            .FirstOrDefaultAsync(i => i.Id == id, cancellationToken);

        if (item is null)
            return Result<ItemResponse>.Failure(ItemErrors.NotFound);

        return Result<ItemResponse>.Success(ToResponse(item));
    }

    public async Task<Result<ItemResponse>> UpdateAsync(
        Guid id,
        UpdateItemRequest request,
        CancellationToken cancellationToken = default)
    {
        var item = await _dbContext.Items
            .FirstOrDefaultAsync(i => i.Id == id, cancellationToken);

        if (item is null)
            return Result<ItemResponse>.Failure(ItemErrors.NotFound);

        if (string.IsNullOrWhiteSpace(request.Name))
            return ValidationFailure<ItemResponse>("Item name is required.");

        var normalizedName = request.Name.Trim();

        if (normalizedName.Length > 200)
            return ValidationFailure<ItemResponse>("Item name cannot exceed 200 characters.");

        var categoryExists = await _dbContext.Categories
            .AnyAsync(c => c.Id == request.CategoryId, cancellationToken);
        if (!categoryExists)
            return ValidationFailure<ItemResponse>("Category not found.");

        var unitExists = await _dbContext.Units
            .AnyAsync(u => u.Id == request.UnitId, cancellationToken);
        if (!unitExists)
            return ValidationFailure<ItemResponse>("Unit not found.");

        item.UpdateDetails(normalizedName, request.CategoryId, request.UnitId);

        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<ItemResponse>.Success(ToResponse(item));
    }

    public async Task<Result<ItemResponse>> ChangeStatusAsync(
        Guid id,
        bool isActive,
        CancellationToken cancellationToken = default)
    {
        var item = await _dbContext.Items
            .FirstOrDefaultAsync(i => i.Id == id, cancellationToken);

        if (item is null)
            return Result<ItemResponse>.Failure(ItemErrors.NotFound);

        item.SetActive(isActive);

        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<ItemResponse>.Success(ToResponse(item));
    }

    public async Task<Result> DeleteAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var item = await _dbContext.Items
            .FirstOrDefaultAsync(i => i.Id == id, cancellationToken);

        if (item is null)
            return Result.Failure(ItemErrors.NotFound);

        var hasPriceHistory = await _dbContext.Prices
            .AnyAsync(price => price.ItemId == id, cancellationToken);

        var hasProposalHistory = await _dbContext.PriceProposalLines
            .AnyAsync(line => line.ItemId == id, cancellationToken);

        if (hasPriceHistory || hasProposalHistory)
            return Result.Failure(ItemErrors.HasHistory);

        _dbContext.Items.Remove(item);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }

    private static Result<T> ValidationFailure<T>(string description)
    {
        return Result<T>.Failure(new Error(ItemErrors.ValidationCode, description));
    }

    private static ItemResponse ToResponse(Item item)
    {
        return new ItemResponse(
            item.Id,
            item.Code,
            item.Name,
            item.CategoryId,
            item.UnitId,
            item.IsActive,
            item.CreatedAtUtc,
            item.UpdatedAtUtc);
    }

    public async Task<ItemLookupResponse?> FindByIdAsync(
        Guid itemId,
        CancellationToken cancellationToken = default)
    {
        var item = await _dbContext.Items
            .AsNoTracking()
            .FirstOrDefaultAsync(i => i.Id == itemId, cancellationToken);

        if (item is null)
            return null;

        return new ItemLookupResponse(
            item.Id,
            item.Code,
            item.Name,
            item.IsActive);
    }
}
