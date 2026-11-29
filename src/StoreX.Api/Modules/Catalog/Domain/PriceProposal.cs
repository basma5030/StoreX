using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Catalog.Domain;

public sealed class PriceProposal : AuditableEntity
{
    private readonly List<PriceProposalLine> _lines = new();

    public byte[]? RowVersion { get; private set; }
    public PriceProposalStatus Status { get; private set; }
    public IReadOnlyCollection<PriceProposalLine> Lines => _lines.AsReadOnly();

    public PriceProposal()
    {
        Status = PriceProposalStatus.Pending;
    }

    public void AddLine(Guid itemId, decimal proposedAmount)
    {
        if (Status != PriceProposalStatus.Pending)
            throw new InvalidOperationException("Lines can only be added to pending proposals.");

        if (_lines.Any(line => line.ItemId == itemId))
            throw new InvalidOperationException("This item is already in the proposal.");

        var line = new PriceProposalLine(Id, itemId, proposedAmount);
        _lines.Add(line);
    }

    public void Approve()
    {
        EnsureHasLines();

        if (Status != PriceProposalStatus.Pending && Status != PriceProposalStatus.PartiallyApproved)
            throw new InvalidOperationException("Only pending or partially approved proposals can be approved.");

        Status = PriceProposalStatus.Approved;
    }

    public void PartiallyApprove()
    {
        EnsureHasLines();

        if (Status != PriceProposalStatus.Pending)
            throw new InvalidOperationException("Only pending proposals can be partially approved.");

        Status = PriceProposalStatus.PartiallyApproved;
    }

    public void Reject()
    {
        if (Status != PriceProposalStatus.Pending && Status != PriceProposalStatus.PartiallyApproved)
            throw new InvalidOperationException("Only pending or partially approved proposals can be rejected.");

        Status = PriceProposalStatus.Rejected;
    }

    public void Cancel()
    {
        if (Status != PriceProposalStatus.Pending)
            throw new InvalidOperationException("Only pending proposals can be cancelled.");

        Status = PriceProposalStatus.Cancelled;
    }

    private void EnsureHasLines()
    {
        if (_lines.Count == 0)
            throw new InvalidOperationException("A proposal must contain at least one line.");
    }
}
