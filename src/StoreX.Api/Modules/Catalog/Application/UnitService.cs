using Microsoft.EntityFrameworkCore;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Catalog.Contracts;
using StoreX.Api.Modules.Catalog.Domain;
using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Catalog.Application;

public sealed class UnitService : IUnitService
{
    private readonly StoreXDbContext _dbContext;

    public UnitService(StoreXDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<Result<UnitResponse>> CreateAsync(
        CreateUnitRequest request,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            return ValidationFailure<UnitResponse>("Unit name is required.");

        var normalizedName = request.Name.Trim();

        if (normalizedName.Length > 150)
            return ValidationFailure<UnitResponse>("Unit name cannot exceed 150 characters.");

        if (string.IsNullOrWhiteSpace(request.Code))
            return ValidationFailure<UnitResponse>("Unit code is required.");

        var normalizedCode = request.Code.Trim().ToUpperInvariant();

        if (normalizedCode.Length > 20)
            return ValidationFailure<UnitResponse>("Unit code cannot exceed 20 characters.");

        var exists = await _dbContext.Units
            .IgnoreQueryFilters()
            .AnyAsync(u => u.Code == normalizedCode, cancellationToken);

        if (exists)
            return Result<UnitResponse>.Failure(UnitErrors.DuplicateCode);

        var unit = new Unit(normalizedCode, normalizedName);

        _dbContext.Units.Add(unit);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<UnitResponse>.Success(ToResponse(unit));
    }

    public async Task<PagedResult<UnitResponse>> GetAllAsync(
        PagedRequest request,
        CancellationToken cancellationToken = default)
    {
        var query = _dbContext.Units
            .AsNoTracking()
            .OrderBy(u => u.Code);

        var totalCount = await query.CountAsync(cancellationToken);

        var units = await query
            .Skip(request.Skip)
            .Take(request.SafePageSize)
            .ToListAsync(cancellationToken);

        var items = units.Select(ToResponse).ToList();

        return new PagedResult<UnitResponse>(
            items,
            request.SafePageNumber,
            request.SafePageSize,
            totalCount);
    }

    public async Task<Result<UnitResponse>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var unit = await _dbContext.Units
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == id, cancellationToken);

        if (unit is null)
            return Result<UnitResponse>.Failure(UnitErrors.NotFound);

        return Result<UnitResponse>.Success(ToResponse(unit));
    }

    public async Task<Result<UnitResponse>> UpdateAsync(
        Guid id,
        UpdateUnitRequest request,
        CancellationToken cancellationToken = default)
    {
        var unit = await _dbContext.Units
            .FirstOrDefaultAsync(u => u.Id == id, cancellationToken);

        if (unit is null)
            return Result<UnitResponse>.Failure(UnitErrors.NotFound);

        if (string.IsNullOrWhiteSpace(request.Name))
            return ValidationFailure<UnitResponse>("Unit name is required.");

        var normalizedName = request.Name.Trim();

        if (normalizedName.Length > 150)
            return ValidationFailure<UnitResponse>("Unit name cannot exceed 150 characters.");

        unit.UpdateDetails(normalizedName);

        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<UnitResponse>.Success(ToResponse(unit));
    }

    public async Task<Result> DeleteAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var unit = await _dbContext.Units
            .FirstOrDefaultAsync(u => u.Id == id, cancellationToken);

        if (unit is null)
            return Result.Failure(UnitErrors.NotFound);

        // Include soft-deleted items: they still preserve historical references.
        var hasItemReferences = await _dbContext.Items
            .IgnoreQueryFilters()
            .AnyAsync(item => item.UnitId == id, cancellationToken);

        if (hasItemReferences)
            return Result.Failure(UnitErrors.InUse);

        _dbContext.Units.Remove(unit);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }

    private static Result<T> ValidationFailure<T>(string description)
    {
        return Result<T>.Failure(new Error(UnitErrors.ValidationCode, description));
    }

    private static UnitResponse ToResponse(Unit unit)
    {
        return new UnitResponse(
            unit.Id,
            unit.Code,
            unit.Name,
            unit.CreatedAtUtc,
            unit.UpdatedAtUtc);
    }
}
