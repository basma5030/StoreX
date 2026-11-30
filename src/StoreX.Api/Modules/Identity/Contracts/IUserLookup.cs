

namespace StoreX.Api.Modules.Identity.Contracts;

public interface IUserLookup
{
    Task<string?> GetDisplayNameAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<Guid, string>> GetDisplayNamesAsync(
        IReadOnlyCollection<Guid> userIds,
        CancellationToken cancellationToken = default);
}

