namespace StoreX.Api.Modules.Treasury.Contracts;

public sealed record CreateCashTransferRequest(
    DateOnly Date,
    Guid FromCashboxId,
    Guid ToCashboxId,
    decimal Amount,
    string? Description = null);
