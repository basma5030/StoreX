using StoreX.Api.Modules.Treasury.Domain;

namespace StoreX.Api.Modules.Treasury.Contracts;

public sealed record CreateReceiptRequest(
    Guid BranchId,
    DateOnly Date,
    TreasuryAccountType TreasuryAccountType,
    Guid TreasuryAccountId,
    Guid CustomerId,
    decimal Amount,
    string? Description = null);
