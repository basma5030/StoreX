namespace StoreX.Api.Modules.Treasury.Contracts;

public sealed record UpdateCashTransferRequest(
    DateOnly Date,
    Guid FromCashboxId,
    Guid ToCashboxId,
    decimal Amount,
    string? Description = null);
