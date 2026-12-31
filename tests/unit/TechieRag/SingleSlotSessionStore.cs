using TechieRag.Abstractions;
using TechieRag.Models;

namespace TechieRag.Tests.Unit;

/// <summary>A host's store that keeps one session and ignores the connector name it is asked for.</summary>
internal sealed class SingleSlotSessionStore : ISubscriptionSessionStore
{
    public SubscriptionSession? Session { get; set; }

    public Task<SubscriptionSession?> LoadAsync(string connectorName, CancellationToken cancellationToken = default) =>
        Task.FromResult(Session);

    public Task SaveAsync(SubscriptionSession session, CancellationToken cancellationToken = default)
    {
        Session = session;
        return Task.CompletedTask;
    }

    public Task ClearAsync(string connectorName, CancellationToken cancellationToken = default)
    {
        Session = null;
        return Task.CompletedTask;
    }
}
