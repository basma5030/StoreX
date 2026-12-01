using StoreX.Api.Modules.Treasury.Contracts;
using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Treasury.Application;

public interface IBankAccountService
{
    Task<Result<BankAccountResponse>> CreateAsync(
        CreateBankAccountRequest request,
        CancellationToken cancellationToken = default);

    Task<PagedResult<BankAccountResponse>> GetAllAsync(
        PagedRequest request,
        string? search = null,
        bool? isActive = null,
        CancellationToken cancellationToken = default);

    Task<Result<BankAccountResponse>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<Result<BankAccountResponse>> UpdateAsync(
        Guid id,
        UpdateBankAccountRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<BankAccountResponse>> ChangeStatusAsync(
        Guid id,
        bool isActive,
        CancellationToken cancellationToken = default);
}
