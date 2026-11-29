using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Catalog.Domain;

public sealed class PriceProposalLine : Entity
{
    public Guid PriceProposalId { get; private set; }
    public Guid ItemId { get; private set; }
    public Guid? ExpectedCurrentPriceId { get; private set; }
    public decimal ProposedAmount { get; private set; }
    public bool IsApproved { get; private set; }

    private PriceProposalLine() { }

    public PriceProposalLine(
        Guid priceProposalId,
        Guid itemId,
        decimal proposedAmount,
        Guid? expectedCurrentPriceId = null)
    {
        if (priceProposalId == Guid.Empty)
            throw new ArgumentException("Proposal ID cannot be empty.", nameof(priceProposalId));

        if (itemId == Guid.Empty)
            throw new ArgumentException("Item ID cannot be empty.", nameof(itemId));

        CatalogMoney.ValidateAmount(proposedAmount, nameof(proposedAmount));

        PriceProposalId = priceProposalId;
        ItemId = itemId;
        ExpectedCurrentPriceId = expectedCurrentPriceId;
        ProposedAmount = proposedAmount;
        IsApproved = false;
    }

    public void Approve()
    {
        IsApproved = true;
    }
}
