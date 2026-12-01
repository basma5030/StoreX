using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Accounting.Application;

public interface IAccountingReportService
{
    Task<Result<TrialBalanceResponse>> GetTrialBalanceAsync(
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken = default);

    Task<Result<AccountStatementResponse>> GetAccountStatementAsync(
        Guid accountId,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken = default);
}
