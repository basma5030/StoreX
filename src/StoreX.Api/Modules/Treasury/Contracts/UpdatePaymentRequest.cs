using StoreX.Api.Modules.Treasury.Domain;

namespace StoreX.Api.Modules.Treasury.Contracts;

public sealed record UpdatePaymentRequest(
    DateOnly Date,
    TreasuryAccountType TreasuryAccountType,
    Guid TreasuryAccountId,
    Guid SupplierId,
    decimal Amount,
    string? Description = null);
