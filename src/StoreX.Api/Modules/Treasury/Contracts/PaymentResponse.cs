using StoreX.Api.Modules.Treasury.Domain;

namespace StoreX.Api.Modules.Treasury.Contracts;

public sealed record PaymentResponse(
    Guid Id,
    string Number,
    Guid BranchId,
    DateOnly Date,
    TreasuryAccountType TreasuryAccountType,
    Guid TreasuryAccountId,
    Guid SupplierId,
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
