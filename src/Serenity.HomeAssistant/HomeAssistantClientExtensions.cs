using HomeAssistant.Client.Models;
using HomeAssistant.Client.Models.Services;

namespace HomeAssistant.Client;

/// <summary>Typed WebSocket commands for <see cref="IHomeAssistantClient"/>: registries, states, services and configuration.</summary>
public static class HomeAssistantClientExtensions
{
    /// <summary>Lists the entity registry (<c>config/entity_registry/list</c>), including disabled entities.</summary>
    /// <param name="client">The client.</param>
    /// <param name="cancellationToken">Cancels waiting for the result.</param>
    public static ValueTask<IReadOnlyList<HomeAssistantEntity>> GetEntitiesAsync(
        this IHomeAssistantClient client,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(client);
        return client.SendCommandAsync<IReadOnlyList<HomeAssistantEntity>>(
            "config/entity_registry/list",
            payload: null,
            cancellationToken
        );
    }

    /// <summary>Lists the device registry (<c>config/device_registry/list</c>), including disabled devices.</summary>
    /// <param name="client">The client.</param>
    /// <param name="cancellationToken">Cancels waiting for the result.</param>
    public static ValueTask<IReadOnlyList<HomeAssistantDevice>> GetDevicesAsync(
        this IHomeAssistantClient client,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(client);
        return client.SendCommandAsync<IReadOnlyList<HomeAssistantDevice>>(
            "config/device_registry/list",
            payload: null,
            cancellationToken
        );
    }

    /// <summary>Lists the area registry (<c>config/area_registry/list</c>).</summary>
    /// <param name="client">The client.</param>
    /// <param name="cancellationToken">Cancels waiting for the result.</param>
    public static ValueTask<IReadOnlyList<HomeAssistantArea>> GetAreasAsync(
        this IHomeAssistantClient client,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(client);
        return client.SendCommandAsync<IReadOnlyList<HomeAssistantArea>>(
            "config/area_registry/list",
            payload: null,
            cancellationToken
        );
    }

    /// <summary>Lists the floor registry (<c>config/floor_registry/list</c>).</summary>
    /// <param name="client">The client.</param>
    /// <param name="cancellationToken">Cancels waiting for the result.</param>
    public static ValueTask<IReadOnlyList<HomeAssistantFloor>> GetFloorsAsync(
        this IHomeAssistantClient client,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(client);
        return client.SendCommandAsync<IReadOnlyList<HomeAssistantFloor>>(
            "config/floor_registry/list",
            payload: null,
            cancellationToken
        );
    }

    /// <summary>Lists the label registry (<c>config/label_registry/list</c>).</summary>
    /// <param name="client">The client.</param>
    /// <param name="cancellationToken">Cancels waiting for the result.</param>
    public static ValueTask<IReadOnlyList<HomeAssistantLabel>> GetLabelsAsync(
        this IHomeAssistantClient client,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(client);
        return client.SendCommandAsync<IReadOnlyList<HomeAssistantLabel>>(
            "config/label_registry/list",
            payload: null,
            cancellationToken
        );
    }

    /// <summary>
    /// Lists categories (<c>config/category_registry/list</c>). Categories are scoped; without a scope, the
    /// <c>automation</c>, <c>script</c> and <c>scene</c> scopes are queried and combined.
    /// </summary>
    /// <param name="client">The client.</param>
    /// <param name="scope">The scope, e.g. <c>automation</c>; <see langword="null"/> for the three standard scopes.</param>
    /// <param name="cancellationToken">Cancels waiting for the result.</param>
    public static async ValueTask<IReadOnlyList<HomeAssistantCategory>> GetCategoriesAsync(
        this IHomeAssistantClient client,
        string? scope = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(client);

        if (scope is not null)
        {
            return await QueryAsync(scope).ConfigureAwait(false);
        }

        IReadOnlyList<HomeAssistantCategory>[] scopes = await Task.WhenAll(
                QueryAsync("automation").AsTask(),
                QueryAsync("script").AsTask(),
                QueryAsync("scene").AsTask()
            )
            .ConfigureAwait(false);

        return [.. scopes.SelectMany(s => s)];

        ValueTask<IReadOnlyList<HomeAssistantCategory>> QueryAsync(string s) =>
            client.SendCommandAsync<IReadOnlyList<HomeAssistantCategory>>(
                "config/category_registry/list",
                new { scope = s },
                cancellationToken
            );
    }

    /// <summary>Lists all services by domain (<c>get_services</c>), with their fields and targets.</summary>
    /// <param name="client">The client.</param>
    /// <param name="cancellationToken">Cancels waiting for the result.</param>
    /// <returns>Services keyed by domain, then by service name.</returns>
    public static ValueTask<
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, HomeAssistantService>>
    > GetServicesAsync(
        this IHomeAssistantClient client,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(client);
        return client.SendCommandAsync<
            IReadOnlyDictionary<string, IReadOnlyDictionary<string, HomeAssistantService>>
        >("get_services", payload: null, cancellationToken);
    }

    /// <summary>Gets the states of all entities (<c>get_states</c>).</summary>
    /// <param name="client">The client.</param>
    /// <param name="cancellationToken">Cancels waiting for the result.</param>
    public static ValueTask<IReadOnlyList<HomeAssistantEntityState>> GetStatesAsync(
        this IHomeAssistantClient client,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(client);
        return client.SendCommandAsync<IReadOnlyList<HomeAssistantEntityState>>(
            "get_states",
            payload: null,
            cancellationToken
        );
    }

    /// <summary>Lists integration config entries (<c>config_entries/get</c>).</summary>
    /// <param name="client">The client.</param>
    /// <param name="domain">Only entries of this integration, e.g. <c>hue</c>; <see langword="null"/> for all.</param>
    /// <param name="cancellationToken">Cancels waiting for the result.</param>
    public static ValueTask<IReadOnlyList<HomeAssistantIntegration>> GetIntegrationsAsync(
        this IHomeAssistantClient client,
        string? domain = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(client);
        return client.SendCommandAsync<IReadOnlyList<HomeAssistantIntegration>>(
            "config_entries/get",
            domain is null ? null : new { domain },
            cancellationToken
        );
    }

    /// <summary>Gets the configuration: location, units, version, components (<c>get_config</c>).</summary>
    /// <param name="client">The client.</param>
    /// <param name="cancellationToken">Cancels waiting for the result.</param>
    public static ValueTask<HomeAssistantConfig> GetConfigAsync(
        this IHomeAssistantClient client,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(client);
        return client.SendCommandAsync<HomeAssistantConfig>(
            "get_config",
            payload: null,
            cancellationToken
        );
    }

    /// <summary>Lists the triggers a device offers: button presses, remote events, ... (<c>device_automation/trigger/list</c>).</summary>
    /// <param name="client">The client.</param>
    /// <param name="deviceId">The device registry id.</param>
    /// <param name="cancellationToken">Cancels waiting for the result.</param>
    public static ValueTask<IReadOnlyList<HomeAssistantDeviceTrigger>> GetDeviceTriggersAsync(
        this IHomeAssistantClient client,
        string deviceId,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentException.ThrowIfNullOrWhiteSpace(deviceId);
        return client.SendCommandAsync<IReadOnlyList<HomeAssistantDeviceTrigger>>(
            "device_automation/trigger/list",
            new { device_id = deviceId },
            cancellationToken
        );
    }

    /// <summary>Calls a service over the WebSocket connection (<c>call_service</c>).</summary>
    /// <param name="client">The client.</param>
    /// <param name="domain">The service domain, e.g. <c>light</c>.</param>
    /// <param name="service">The service name, e.g. <c>turn_on</c>.</param>
    /// <param name="serviceData">The service data, serialized with snake_case names; <see langword="null"/> for none.</param>
    /// <param name="target">The entities, devices, areas, floors or labels to act on; <see langword="null"/> for none.</param>
    /// <param name="returnResponse">Whether to ask for the service response; only for services that return one.</param>
    /// <param name="cancellationToken">Cancels waiting for the result.</param>
    /// <exception cref="HomeAssistantCommandException">The service call failed, e.g. invalid data or unknown service.</exception>
    public static ValueTask<HomeAssistantServiceCallResult> CallServiceAsync(
        this IHomeAssistantClient client,
        string domain,
        string service,
        object? serviceData = null,
        HomeAssistantServiceTarget? target = null,
        bool returnResponse = false,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentException.ThrowIfNullOrWhiteSpace(domain);
        ArgumentException.ThrowIfNullOrWhiteSpace(service);

        return client.SendCommandAsync<HomeAssistantServiceCallResult>(
            "call_service",
            new
            {
                domain,
                service,
                service_data = serviceData,
                target,
                return_response = returnResponse ? true : (bool?)null,
            },
            cancellationToken
        );
    }
}
