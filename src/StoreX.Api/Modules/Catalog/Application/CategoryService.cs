using Microsoft.EntityFrameworkCore;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Catalog.Contracts;
using StoreX.Api.Modules.Catalog.Domain;
using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Catalog.Application;

public sealed class CategoryService : ICategoryService
{
    private readonly StoreXDbContext _dbContext;

    public CategoryService(StoreXDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<Result<CategoryResponse>> CreateAsync(
        CreateCategoryRequest request,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            return ValidationFailure<CategoryResponse>("Category name is required.");

        var normalizedName = request.Name.Trim();

        if (normalizedName.Length > 150)
            return ValidationFailure<CategoryResponse>("Category name cannot exceed 150 characters.");

        if (string.IsNullOrWhiteSpace(request.Code))
            return ValidationFailure<CategoryResponse>("Category code is required.");

        var normalizedCode = request.Code.Trim().ToUpperInvariant();

        if (normalizedCode.Length > 20)
            return ValidationFailure<CategoryResponse>("Category code cannot exceed 20 characters.");

        var exists = await _dbContext.Categories
            .IgnoreQueryFilters()
            .AnyAsync(c => c.Code == normalizedCode, cancellationToken);

        if (exists)
            return Result<CategoryResponse>.Failure(CategoryErrors.DuplicateCode);

        var category = new Category(normalizedCode, normalizedName);

        _dbContext.Categories.Add(category);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<CategoryResponse>.Success(ToResponse(category));
    }

    public async Task<PagedResult<CategoryResponse>> GetAllAsync(
        PagedRequest request,
        CancellationToken cancellationToken = default)
    {
        var query = _dbContext.Categories
            .AsNoTracking()
            .OrderBy(c => c.Code);

        var totalCount = await query.CountAsync(cancellationToken);

        var categories = await query
            .Skip(request.Skip)
            .Take(request.SafePageSize)
            .ToListAsync(cancellationToken);

        var items = categories.Select(ToResponse).ToList();

        return new PagedResult<CategoryResponse>(
            items,
            request.SafePageNumber,
            request.SafePageSize,
            totalCount);
    }

    public async Task<Result<CategoryResponse>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var category = await _dbContext.Categories
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

        if (category is null)
            return Result<CategoryResponse>.Failure(CategoryErrors.NotFound);

        return Result<CategoryResponse>.Success(ToResponse(category));
    }

    public async Task<Result<CategoryResponse>> UpdateAsync(
        Guid id,
        UpdateCategoryRequest request,
        CancellationToken cancellationToken = default)
    {
        var category = await _dbContext.Categories
            .FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

        if (category is null)
            return Result<CategoryResponse>.Failure(CategoryErrors.NotFound);

        if (string.IsNullOrWhiteSpace(request.Name))
            return ValidationFailure<CategoryResponse>("Category name is required.");

        var normalizedName = request.Name.Trim();

        if (normalizedName.Length > 150)
            return ValidationFailure<CategoryResponse>("Category name cannot exceed 150 characters.");

        category.UpdateDetails(normalizedName);

        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<CategoryResponse>.Success(ToResponse(category));
    }

    public async Task<Result> DeleteAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var category = await _dbContext.Categories
            .FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

        if (category is null)
            return Result.Failure(CategoryErrors.NotFound);

        // Include soft-deleted items: they still preserve historical references.
        var hasItemReferences = await _dbContext.Items
            .IgnoreQueryFilters()
            .AnyAsync(item => item.CategoryId == id, cancellationToken);

        if (hasItemReferences)
            return Result.Failure(CategoryErrors.InUse);

        _dbContext.Categories.Remove(category);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }

    private static Result<T> ValidationFailure<T>(string description)
    {
        return Result<T>.Failure(new Error(CategoryErrors.ValidationCode, description));
    }

    private static CategoryResponse ToResponse(Category category)
    {
        return new CategoryResponse(
            category.Id,
            category.Code,
            category.Name,
            category.CreatedAtUtc,
            category.UpdatedAtUtc);
    }
}
