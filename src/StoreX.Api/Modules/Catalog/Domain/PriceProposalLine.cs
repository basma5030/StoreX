using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Catalog.Domain;

public sealed class PriceProposalLine : Entity
{
    public Guid PriceProposalId { get; private set; }
    public Guid ItemId { get; private set; }
    public decimal ProposedAmount { get; private set; }
    public bool IsApproved { get; private set; }

    private PriceProposalLine() { }

    public PriceProposalLine(Guid priceProposalId, Guid itemId, decimal proposedAmount)
    {
        if (priceProposalId == Guid.Empty)
            throw new ArgumentException("Proposal ID cannot be empty.", nameof(priceProposalId));

        if (itemId == Guid.Empty)
            throw new ArgumentException("Item ID cannot be empty.", nameof(itemId));

        if (proposedAmount <= 0)
            throw new ArgumentException("Proposed amount must be greater than zero.", nameof(proposedAmount));

        PriceProposalId = priceProposalId;
        ItemId = itemId;
        ProposedAmount = proposedAmount;
        IsApproved = false;
    }

    public void Approve()
    {
        IsApproved = true;
    }
}
