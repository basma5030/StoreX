namespace StoreX.Api.Modules.Catalog.Contracts;

public sealed record PriceResponse(
    Guid ItemId,
    decimal Amount,
    DateTime ValidFromUtc,
    DateTime? ValidToUtc);
