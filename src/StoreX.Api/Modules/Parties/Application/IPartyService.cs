using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Modules.Parties.Contracts;
using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Parties.Application;

public interface IPartyService
{
    Task<Result<PartyResponse>> CreateAsync(
        PartyType partyType,
        CreatePartyRequest request,
        CancellationToken cancellationToken = default);

    Task<PagedResult<PartyResponse>> GetAllAsync(
        PartyType partyType,
        PagedRequest request,
        string? search = null,
        bool? isActive = null,
        bool includeArchived = false,
        CancellationToken cancellationToken = default);

    Task<Result<PartyResponse>> GetByIdAsync(
        PartyType partyType,
        Guid id,
        CancellationToken cancellationToken = default);

    Task<Result<PartyResponse>> UpdateAsync(
        PartyType partyType,
        Guid id,
        UpdatePartyRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<PartyResponse>> ChangeStatusAsync(
        PartyType partyType,
        Guid id,
        bool isActive,
        CancellationToken cancellationToken = default);

    Task<Result<PartyResponse>> ArchiveAsync(
        PartyType partyType,
        Guid id,
        CancellationToken cancellationToken = default);

    Task<Result<PartyResponse>> RestoreAsync(
        PartyType partyType,
        Guid id,
        CancellationToken cancellationToken = default);
}
