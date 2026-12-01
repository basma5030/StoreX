using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Shared;

namespace StoreX.Tests.Fakes;

public sealed class FakePostingService : IPostingService
{
    private readonly List<PostJournalEntryRequest> _posted = [];
    private readonly List<(Guid EntryId, string Reason)> _reversed = [];

    public Error? NextError { get; set; }

    public IReadOnlyList<PostJournalEntryRequest> PostedRequests => _posted;

    public IReadOnlyList<(Guid EntryId, string Reason)> Reversals => _reversed;

    public Task<Result<Guid>> PostAsync(
        PostJournalEntryRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (NextError is not null)
            return Task.FromResult(Result<Guid>.Failure(NextError));

        _posted.Add(request);

        return Task.FromResult(Result<Guid>.Success(Guid.NewGuid()));
    }

    public Task<Result<Guid>> ReverseAsync(
        Guid journalEntryId,
        string reason,
        CancellationToken cancellationToken = default)
    {
        if (NextError is not null)
            return Task.FromResult(Result<Guid>.Failure(NextError));

        _reversed.Add((journalEntryId, reason));

        return Task.FromResult(Result<Guid>.Success(Guid.NewGuid()));
    }
}
