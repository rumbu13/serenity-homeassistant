namespace HomeAssistant.Client;

/// <summary>
/// A WebSocket subscription, read with <c>await foreach</c>. It is restored automatically after a reconnect.
/// Dispose it to unsubscribe.
/// </summary>
/// <typeparam name="T">The item type.</typeparam>
/// <remarks>
/// Items are buffered up to <see cref="Configuration.HomeAssistantOptions.SubscriptionChannelCapacity"/>; when the reader falls
/// behind, the oldest items are dropped and a warning is logged.
/// </remarks>
public interface IHomeAssistantSubscription<out T> : IAsyncEnumerable<T>, IAsyncDisposable
{
    /// <summary>The client-side identifier of this subscription; stable across reconnects.</summary>
    string SubscriptionId { get; }
}
