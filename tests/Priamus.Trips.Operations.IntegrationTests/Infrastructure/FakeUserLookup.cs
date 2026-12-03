using Priamus.Trips.Identity.Contracts;

namespace Priamus.Trips.Operations.IntegrationTests.Infrastructure;

/// <summary>
/// Hand-written <see cref="IUserLookup"/> over the accounts a test fills; an id with no account is absent.
/// </summary>
public sealed class FakeUserLookup : IUserLookup
{
    /// <summary>The accounts the lookup knows, by identifier.</summary>
    public Dictionary<Guid, UserAccount> Accounts { get; } = [];

    /// <inheritdoc />
    public Task<IReadOnlyDictionary<Guid, UserAccount>> GetAccountsAsync(
        IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<Guid, UserAccount>>(
            Accounts.Where(a => userIds.Contains(a.Key)).ToDictionary(a => a.Key, a => a.Value));

    /// <inheritdoc />
    public Task<IReadOnlyList<UserAccount>> ListDriverAccountsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<UserAccount>>([.. Accounts.Values.Where(a => a.IsDriver)]);
}
