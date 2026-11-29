using StoreX.Api.Modules.Catalog.Domain;

namespace StoreX.Tests;

public class PriceProposalTests
{
    [Fact]
    public void Constructor_ShouldStartAsPending()
    {
        var proposal = new PriceProposal();
        Assert.Equal(PriceProposalStatus.Pending, proposal.Status);
    }

    [Fact]
    public void AddLine_ShouldAddLineSuccessfully()
    {
        var proposal = new PriceProposal();
        var itemId = Guid.NewGuid();

        proposal.AddLine(itemId, 150m);

        Assert.Single(proposal.Lines);
        Assert.Equal(itemId, proposal.Lines.First().ItemId);
    }

    [Fact]
    public void AddLine_ShouldThrow_WhenItemIsDuplicated()
    {
        var proposal = new PriceProposal();
        var itemId = Guid.NewGuid();
        proposal.AddLine(itemId, 150m);

        var exception = Assert.Throws<InvalidOperationException>(
            () => proposal.AddLine(itemId, 180m));

        Assert.Contains("already in the proposal", exception.Message);
    }

    [Fact]
    public void Approve_ShouldChangeStatusToApproved_WhenProposalHasLines()
    {
        var proposal = CreateProposalWithLine();

        proposal.Approve();

        Assert.Equal(PriceProposalStatus.Approved, proposal.Status);
    }

    [Fact]
    public void Approve_ShouldThrow_WhenProposalHasNoLines()
    {
        var proposal = new PriceProposal();

        Assert.Throws<InvalidOperationException>(() => proposal.Approve());
        Assert.Equal(PriceProposalStatus.Pending, proposal.Status);
    }

    [Fact]
    public void PartiallyApprove_ShouldChangeStatus_WhenProposalHasLines()
    {
        var proposal = CreateProposalWithLine();

        proposal.PartiallyApprove();

        Assert.Equal(PriceProposalStatus.PartiallyApproved, proposal.Status);
    }

    [Fact]
    public void PartiallyApprove_ShouldThrow_WhenProposalHasNoLines()
    {
        var proposal = new PriceProposal();

        Assert.Throws<InvalidOperationException>(() => proposal.PartiallyApprove());
        Assert.Equal(PriceProposalStatus.Pending, proposal.Status);
    }

    [Fact]
    public void Reject_ShouldChangeStatusToRejected()
    {
        var proposal = new PriceProposal();

        proposal.Reject();

        Assert.Equal(PriceProposalStatus.Rejected, proposal.Status);
    }

    [Fact]
    public void Reject_ShouldAllowPartiallyApprovedProposal()
    {
        var proposal = CreateProposalWithLine();
        proposal.PartiallyApprove();

        proposal.Reject();

        Assert.Equal(PriceProposalStatus.Rejected, proposal.Status);
    }

    [Theory]
    [InlineData(PriceProposalStatus.Approved)]
    [InlineData(PriceProposalStatus.Rejected)]
    [InlineData(PriceProposalStatus.Cancelled)]
    public void AddLine_ShouldThrow_WhenProposalIsTerminal(PriceProposalStatus terminalStatus)
    {
        var proposal = CreateProposalWithLine();

        switch (terminalStatus)
        {
            case PriceProposalStatus.Approved:
                proposal.Approve();
                break;
            case PriceProposalStatus.Rejected:
                proposal.Reject();
                break;
            case PriceProposalStatus.Cancelled:
                proposal.Cancel();
                break;
        }

        Assert.Throws<InvalidOperationException>(
            () => proposal.AddLine(Guid.NewGuid(), 200m));
        Assert.Single(proposal.Lines);
    }

    [Fact]
    public void Approve_ShouldThrow_WhenProposalIsAlreadyRejected()
    {
        var proposal = CreateProposalWithLine();
        proposal.Reject();

        Assert.Throws<InvalidOperationException>(() => proposal.Approve());
    }

    [Fact]
    public void Cancel_ShouldThrow_WhenProposalIsAlreadyApproved()
    {
        var proposal = CreateProposalWithLine();
        proposal.Approve();

        Assert.Throws<InvalidOperationException>(() => proposal.Cancel());
    }

    [Fact]
    public void Cancel_ShouldThrow_WhenProposalIsPartiallyApproved()
    {
        var proposal = CreateProposalWithLine();
        proposal.PartiallyApprove();

        Assert.Throws<InvalidOperationException>(() => proposal.Cancel());
        Assert.Equal(PriceProposalStatus.PartiallyApproved, proposal.Status);
    }

    private static PriceProposal CreateProposalWithLine()
    {
        var proposal = new PriceProposal();
        proposal.AddLine(Guid.NewGuid(), 150m);
        return proposal;
    }
}
