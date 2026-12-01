using StoreX.Api.Modules.Treasury.Domain;

namespace StoreX.Api.Modules.Treasury.Contracts;

public sealed record CashTransferResponse(
    Guid Id,
    string Number,
    DateOnly Date,
    Guid FromCashboxId,
    Guid ToCashboxId,
    decimal Amount,
    string? Description,
    DocumentStatus Status,
    Guid? JournalEntryId,
    DateTime? ConfirmedAtUtc,
    Guid? ReversalJournalEntryId,
    DateTime? ReversedAtUtc,
    string? ReversalReason,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc);
