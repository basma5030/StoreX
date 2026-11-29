namespace StoreX.Api.Modules.Catalog.Contracts;

public sealed record PriceProposalLineResponse(
    Guid Id,
    Guid ItemId,
    decimal ProposedAmount,
    bool IsApproved);
