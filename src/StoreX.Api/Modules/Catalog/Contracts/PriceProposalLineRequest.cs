namespace StoreX.Api.Modules.Catalog.Contracts;

public sealed record PriceProposalLineRequest(
    Guid ItemId,
    decimal ProposedAmount);
