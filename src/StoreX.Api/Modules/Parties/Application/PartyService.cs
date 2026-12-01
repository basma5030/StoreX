using Microsoft.EntityFrameworkCore;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Modules.Parties.Contracts;
using StoreX.Api.Modules.Parties.Domain;
using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Parties.Application;

public sealed class PartyService : IPartyService
{
    private readonly StoreXDbContext _dbContext;

    public PartyService(StoreXDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    // ---------- Create ----------

    public Task<Result<PartyResponse>> CreateAsync(
        PartyType partyType,
        CreatePartyRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        return partyType switch
        {
            PartyType.Customer => CreateCoreAsync(
                _dbContext.Customers,
                (code, name, phone, email, address, tax, limit, notes) =>
                    new Customer(code, name, phone, email, address, tax, limit, notes),
                request,
                cancellationToken),

            PartyType.Supplier => CreateCoreAsync(
                _dbContext.Suppliers,
                (code, name, phone, email, address, tax, limit, notes) =>
                    new Supplier(code, name, phone, email, address, tax, limit, notes),
                request,
                cancellationToken),

            _ => throw new ArgumentOutOfRangeException(nameof(partyType))
        };
    }

    private async Task<Result<PartyResponse>> CreateCoreAsync<TParty>(
        DbSet<TParty> set,
        Func<string, string, string?, string?, string?, string?, decimal, string?, TParty> factory,
        CreatePartyRequest request,
        CancellationToken cancellationToken)
        where TParty : Party
    {
        if (string.IsNullOrWhiteSpace(request.Code))
            return ValidationFailure("Party code is required.");

        if (string.IsNullOrWhiteSpace(request.Name))
            return ValidationFailure("Party name is required.");

        TParty party;

        try
        {
            party = factory(
                request.Code,
                request.Name,
                request.Phone,
                request.Email,
                request.Address,
                request.TaxNumber,
                request.CreditLimit,
                request.Notes);
        }
        catch (ArgumentException exception)
        {
            return ValidationFailure(CleanMessage(exception));
        }

        var code = party.Code;

        var exists = await set.AnyAsync(
            existing => existing.Code == code,
            cancellationToken);

        if (exists)
            return Result<PartyResponse>.Failure(PartyErrors.DuplicateCode);

        set.Add(party);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<PartyResponse>.Success(ToResponse(party));
    }

    // ---------- Read ----------

    public Task<PagedResult<PartyResponse>> GetAllAsync(
        PartyType partyType,
        PagedRequest request,
        string? search = null,
        bool? isActive = null,
        bool includeArchived = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        return partyType switch
        {
            PartyType.Customer => GetAllCoreAsync(
                _dbContext.Customers, request, search, isActive,
                includeArchived, cancellationToken),

            PartyType.Supplier => GetAllCoreAsync(
                _dbContext.Suppliers, request, search, isActive,
                includeArchived, cancellationToken),

            _ => throw new ArgumentOutOfRangeException(nameof(partyType))
        };
    }

    private static async Task<PagedResult<PartyResponse>> GetAllCoreAsync<TParty>(
        DbSet<TParty> set,
        PagedRequest request,
        string? search,
        bool? isActive,
        bool includeArchived,
        CancellationToken cancellationToken)
        where TParty : Party
    {
        IQueryable<TParty> query = set.AsNoTracking();

        if (!includeArchived)
            query = query.Where(party => !party.IsArchived);

        if (isActive.HasValue)
        {
            var active = isActive.Value;
            query = query.Where(party => party.IsActive == active);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            var upperTerm = term.ToUpperInvariant();

            query = query.Where(party =>
                party.Code.Contains(upperTerm) ||
                party.Name.Contains(term) ||
                (party.Phone != null && party.Phone.Contains(term)));
        }

        var ordered = query.OrderBy(party => party.Code);

        var totalCount = await ordered.CountAsync(cancellationToken);

        var parties = await ordered
            .Skip(request.Skip)
            .Take(request.SafePageSize)
            .ToListAsync(cancellationToken);

        var items = parties.Select(party => ToResponse(party)).ToList();

        return new PagedResult<PartyResponse>(
            items,
            request.SafePageNumber,
            request.SafePageSize,
            totalCount);
    }

    public Task<Result<PartyResponse>> GetByIdAsync(
        PartyType partyType,
        Guid id,
        CancellationToken cancellationToken = default)
    {
        return partyType switch
        {
            PartyType.Customer => GetByIdCoreAsync(
                _dbContext.Customers, id, cancellationToken),

            PartyType.Supplier => GetByIdCoreAsync(
                _dbContext.Suppliers, id, cancellationToken),

            _ => throw new ArgumentOutOfRangeException(nameof(partyType))
        };
    }

    private static async Task<Result<PartyResponse>> GetByIdCoreAsync<TParty>(
        DbSet<TParty> set,
        Guid id,
        CancellationToken cancellationToken)
        where TParty : Party
    {
        var party = await set
            .AsNoTracking()
            .FirstOrDefaultAsync(existing => existing.Id == id, cancellationToken);

        return party is null
            ? Result<PartyResponse>.Failure(PartyErrors.NotFound)
            : Result<PartyResponse>.Success(ToResponse(party));
    }

    // ---------- Change ----------

    public Task<Result<PartyResponse>> UpdateAsync(
        PartyType partyType,
        Guid id,
        UpdatePartyRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        Error? Mutation(Party party)
        {
            if (party.IsArchived)
                return PartyErrors.Archived;

            if (string.IsNullOrWhiteSpace(request.Name))
                return PartyErrors.Validation("Party name is required.");

            try
            {
                party.UpdateDetails(
                    request.Name,
                    request.Phone,
                    request.Email,
                    request.Address,
                    request.TaxNumber,
                    request.CreditLimit,
                    request.Notes);
            }
            catch (ArgumentException exception)
            {
                return PartyErrors.Validation(CleanMessage(exception));
            }

            return null;
        }

        return MutateAsync(partyType, id, Mutation, cancellationToken);
    }

    public Task<Result<PartyResponse>> ChangeStatusAsync(
        PartyType partyType,
        Guid id,
        bool isActive,
        CancellationToken cancellationToken = default)
    {
        Error? Mutation(Party party)
        {
            if (party.IsArchived)
                return PartyErrors.Archived;

            party.SetActive(isActive);
            return null;
        }

        return MutateAsync(partyType, id, Mutation, cancellationToken);
    }

    public Task<Result<PartyResponse>> ArchiveAsync(
        PartyType partyType,
        Guid id,
        CancellationToken cancellationToken = default)
    {
        static Error? Mutation(Party party)
        {
            if (party.IsArchived)
                return PartyErrors.AlreadyArchived;

            party.Archive();
            return null;
        }

        return MutateAsync(partyType, id, Mutation, cancellationToken);
    }

    public Task<Result<PartyResponse>> RestoreAsync(
        PartyType partyType,
        Guid id,
        CancellationToken cancellationToken = default)
    {
        static Error? Mutation(Party party)
        {
            if (!party.IsArchived)
                return PartyErrors.NotArchived;

            party.Restore();
            return null;
        }

        return MutateAsync(partyType, id, Mutation, cancellationToken);
    }

    private Task<Result<PartyResponse>> MutateAsync(
        PartyType partyType,
        Guid id,
        Func<Party, Error?> mutation,
        CancellationToken cancellationToken)
    {
        return partyType switch
        {
            PartyType.Customer => MutateCoreAsync(
                _dbContext.Customers, id, mutation, cancellationToken),

            PartyType.Supplier => MutateCoreAsync(
                _dbContext.Suppliers, id, mutation, cancellationToken),

            _ => throw new ArgumentOutOfRangeException(nameof(partyType))
        };
    }

    // Loads the party, applies the change and saves once.
    // If the change returns an error, nothing is saved.
    private async Task<Result<PartyResponse>> MutateCoreAsync<TParty>(
        DbSet<TParty> set,
        Guid id,
        Func<Party, Error?> mutation,
        CancellationToken cancellationToken)
        where TParty : Party
    {
        var party = await set.FirstOrDefaultAsync(
            existing => existing.Id == id,
            cancellationToken);

        if (party is null)
            return Result<PartyResponse>.Failure(PartyErrors.NotFound);

        var error = mutation(party);

        if (error is not null)
            return Result<PartyResponse>.Failure(error);

        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<PartyResponse>.Success(ToResponse(party));
    }

    // ---------- Helpers ----------

    private static Result<PartyResponse> ValidationFailure(string description)
    {
        return Result<PartyResponse>.Failure(
            PartyErrors.Validation(description));
    }

    // ArgumentException appends " (Parameter 'x')" to its message.
    private static string CleanMessage(ArgumentException exception)
    {
        var message = exception.Message;
        var index = message.IndexOf(" (Parameter", StringComparison.Ordinal);

        return index > 0 ? message[..index] : message;
    }

    private static PartyResponse ToResponse(Party party)
    {
        return new PartyResponse(
            party.PartyType,
            party.Id,
            party.Code,
            party.Name,
            party.Phone,
            party.Email,
            party.Address,
            party.TaxNumber,
            party.CreditLimit,
            party.Notes,
            party.IsActive,
            party.IsArchived,
            party.CreatedAtUtc,
            party.UpdatedAtUtc);
    }
}
