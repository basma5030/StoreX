using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Accounting.Application;

public interface IAccountService
{
    Task<Result<AccountResponse>> CreateAsync(
        CreateAccountRequest request,
        CancellationToken cancellationToken = default);

    Task<PagedResult<AccountResponse>> GetAllAsync(
        PagedRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<AccountResponse>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<Result<AccountResponse>> UpdateAsync(
        Guid id,
        UpdateAccountRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<AccountResponse>> ChangeStatusAsync(
        Guid id,
        bool isActive,
        string? rowVersion = null,
        CancellationToken cancellationToken = default);
}
