using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Catalog.Domain;

public static class PriceProposalErrors
{
    public const string NotFoundCode = "Catalog.PriceProposal.NotFound";
    public const string ValidationCode = "Catalog.PriceProposal.Validation";
    public const string ConcurrencyCode = "Catalog.PriceProposal.Concurrency";
    public const string InvalidStateCode = "Catalog.PriceProposal.InvalidState";

    public static readonly Error NotFound =
        new(NotFoundCode, "Price proposal was not found.");

    public static readonly Error Concurrency =
        new(ConcurrencyCode,
            "The price or proposal was changed by another request. Refresh and try again.");

    public static Error Validation(string description) =>
        new(ValidationCode, description);

    public static Error InvalidState(string description) =>
        new(InvalidStateCode, description);
}
