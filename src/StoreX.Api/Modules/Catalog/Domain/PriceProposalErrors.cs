using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Catalog.Domain;

public static class PriceProposalErrors
{
    public const string NotFoundCode = "Catalog.PriceProposal.NotFound";
    public const string ValidationCode = "Catalog.PriceProposal.Validation";
    public const string ConcurrencyCode = "Catalog.PriceProposal.Concurrency";
    public const string InvalidStateCode = "Catalog.PriceProposal.InvalidState";
    public const string SelfApprovalCode = "Catalog.PriceProposal.SelfApproval";
    public const string PriceStartDateConflictCode = "Catalog.PriceProposal.PriceStartDateConflict";

    public static readonly Error NotFound =
        new(NotFoundCode, "Price proposal was not found.");

    public static readonly Error Concurrency =
        new(ConcurrencyCode,
            "The price or proposal was changed by another request. Refresh and try again.");

    public static Error Validation(string description) =>
        new(ValidationCode, description);

    public static Error InvalidState(string description) =>
        new(InvalidStateCode, description);

    public static readonly Error SelfApproval =
        new(SelfApprovalCode, "The creator of a price proposal cannot approve it.");

    public static readonly Error PriceStartDateConflict =
        new(PriceStartDateConflictCode,
            "A current price starts at or after the approval time. Refresh and try again.");
}
