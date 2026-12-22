using System.Text.Json;
using HomeAssistant.Client.Models;

namespace HomeAssistant.Client;

/// <summary>
/// Home Assistant client over the WebSocket API, with access to the REST and Supervisor clients.
/// </summary>
/// <remarks>
/// The client connects on first use (or on <see cref="ConnectAsync"/>). After the first successful connection it
/// reconnects on its own with exponential backoff, restores every subscription, and detects dead connections with
/// a heartbeat. Registry, state and service queries are available as extension methods in <see cref="HomeAssistantClientExtensions"/>.
/// </remarks>
public interface IHomeAssistantClient : IAsyncDisposable
{
    /// <summary>The REST API client.</summary>
    IHomeAssistantRestClient Rest { get; }

    /// <summary>The Supervisor API client (only usable when running as a Home Assistant add-on).</summary>
    IHomeAssistantSupervisorClient Supervisor { get; }

    /// <summary>The current state of the WebSocket connection.</summary>
    HomeAssistantConnectionState ConnectionState { get; }

    /// <summary>
    /// Raised when <see cref="ConnectionState"/> changes. Handlers run on the client's internal loops and must not block;
    /// sending commands from a handler is allowed.
    /// </summary>
    event EventHandler<ConnectionStateChangedEventArgs>? ConnectionStateChanged;

    /// <summary>Connects and authenticates, unless already connected.</summary>
    /// <param name="cancellationToken">Cancels the connection attempt.</param>
    /// <exception cref="UnauthorizedAccessException">The access token was rejected.</exception>
    ValueTask ConnectAsync(CancellationToken cancellationToken = default);

    /// <summary>Sends a WebSocket command and returns its raw <c>result</c>, which may be <see cref="JsonValueKind.Null"/>.</summary>
    /// <param name="commandType">The command type, e.g. <c>get_states</c>.</param>
    /// <param name="payload">Additional command fields; serialized with snake_case names. <see langword="null"/> for none.</param>
    /// <param name="cancellationToken">Cancels waiting for the result.</param>
    /// <exception cref="HomeAssistantCommandException">Home Assistant answered with an error.</exception>
    /// <exception cref="TimeoutException">No answer within <see cref="Configuration.HomeAssistantOptions.CommandTimeout"/>.</exception>
    ValueTask<JsonElement> SendCommandAsync(
        string commandType,
        object? payload = null,
        CancellationToken cancellationToken = default
    );

    /// <summary>Sends a WebSocket command and deserializes its <c>result</c>.</summary>
    /// <typeparam name="TResult">The result type.</typeparam>
    /// <param name="commandType">The command type, e.g. <c>get_states</c>.</param>
    /// <param name="payload">Additional command fields; serialized with snake_case names. <see langword="null"/> for none.</param>
    /// <param name="cancellationToken">Cancels waiting for the result.</param>
    /// <exception cref="HomeAssistantCommandException">Home Assistant answered with an error.</exception>
    /// <exception cref="TimeoutException">No answer within <see cref="Configuration.HomeAssistantOptions.CommandTimeout"/>.</exception>
    /// <exception cref="InvalidOperationException">The result was empty or could not be deserialized into <typeparamref name="TResult"/>.</exception>
    ValueTask<TResult> SendCommandAsync<TResult>(
        string commandType,
        object? payload = null,
        CancellationToken cancellationToken = default
    );

    /// <summary>Subscribes to events on the Home Assistant bus. The subscription survives reconnects.</summary>
    /// <param name="eventType">Only events of this type, or all events when <see langword="null"/>.</param>
    /// <param name="cancellationToken">Ends enumeration of the subscription.</param>
    /// <returns>A subscription; dispose it to unsubscribe.</returns>
    IHomeAssistantSubscription<HomeAssistantEvent> SubscribeEvents(
        string? eventType = null,
        CancellationToken cancellationToken = default
    );

    /// <summary>Subscribes to <c>state_changed</c> events with typed old and new states. The subscription survives reconnects.</summary>
    /// <param name="cancellationToken">Ends enumeration of the subscription.</param>
    /// <returns>A subscription; dispose it to unsubscribe.</returns>
    IHomeAssistantSubscription<HomeAssistantStateChangedEvent> SubscribeStateChanges(
        CancellationToken cancellationToken = default
    );

    /// <summary>Subscribes to an automation trigger. The subscription survives reconnects.</summary>
    /// <param name="trigger">The trigger configuration, e.g. a <see cref="HomeAssistantTriggerSubscriptionRequest"/> or an anonymous object.</param>
    /// <param name="cancellationToken">Ends enumeration of the subscription.</param>
    /// <returns>A subscription; dispose it to unsubscribe.</returns>
    IHomeAssistantSubscription<HomeAssistantTriggerEvent> SubscribeTrigger(
        object trigger,
        CancellationToken cancellationToken = default
    );
}
