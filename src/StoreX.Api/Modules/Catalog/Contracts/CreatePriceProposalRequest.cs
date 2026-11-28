namespace StoreX.Api.Modules.Catalog.Contracts;

public sealed record CreatePriceProposalRequest(
    List<PriceProposalLineRequest> Lines);
