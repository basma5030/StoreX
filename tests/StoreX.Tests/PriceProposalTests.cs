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
    public void Approve_ShouldChangeStatusToApproved()
    {
        var proposal = new PriceProposal();
        proposal.Approve();
        Assert.Equal(PriceProposalStatus.Approved, proposal.Status);
    }

    [Fact]
    public void Reject_ShouldChangeStatusToRejected()
    {
        var proposal = new PriceProposal();
        proposal.Reject();
        Assert.Equal(PriceProposalStatus.Rejected, proposal.Status);
    }

    [Fact]
    public void Approve_ShouldThrow_WhenProposalIsAlreadyRejected()
    {
        var proposal = new PriceProposal();
        proposal.Reject();

       
        Assert.Throws<InvalidOperationException>(() => proposal.Approve());
    }

    [Fact]
    public void Cancel_ShouldThrow_WhenProposalIsAlreadyApproved()
    {
        var proposal = new PriceProposal();
        proposal.Approve();

        Assert.Throws<InvalidOperationException>(() => proposal.Cancel());
    }
}
