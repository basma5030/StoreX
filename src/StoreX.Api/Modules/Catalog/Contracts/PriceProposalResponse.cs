namespace StoreX.Api.Modules.Catalog.Contracts;

public sealed record PriceProposalResponse(
    Guid Id,
    string Status,
    List<PriceProposalLineResponse> Lines,
    DateTime CreatedAtUtc);
