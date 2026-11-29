namespace StoreX.Api.Modules.Catalog.Domain;

public enum PriceProposalStatus
{
    Pending = 0,
    // Value 1 was previously PartiallyApproved. Keep the remaining values stable for persisted rows.
    Approved = 2,
    Rejected = 3,
    Cancelled = 4
}
