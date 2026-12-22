# Serenity.HomeAssistant

A .NET client for the Home Assistant WebSocket, REST, and Supervisor APIs. The WebSocket client reconnects after a dropped connection, restores subscriptions, and monitors the connection with a heartbeat.

## Requirements

- .NET 11 or later.
- A Home Assistant URL and a long-lived access token for the WebSocket and REST APIs.
- The Supervisor API is available only to Home Assistant add-ons.

## Install

Install the `Serenity.HomeAssistant` package from the NuGet feed where it is published. For GitHub Packages, configure an authenticated source for `https://nuget.pkg.github.com/rumbu13/index.json`, then run:

```shell
dotnet add package Serenity.HomeAssistant
```

## Register the clients

`AddHomeAssistantClient` registers the WebSocket, REST, and Supervisor clients with dependency injection. The WebSocket and REST clients share the Home Assistant base URL and access token. Keep the token in configuration or a secret store, not in source control.

```csharp
using HomeAssistant.Client;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

var services = new ServiceCollection();
services.AddLogging();
services.AddHomeAssistantClient(options =>
{
    options.BaseUri = new Uri("http://homeassistant.local:8123");
    options.AccessToken = Environment.GetEnvironmentVariable("HOME_ASSISTANT_TOKEN")
        ?? throw new InvalidOperationException("HOME_ASSISTANT_TOKEN is not set.");
});

await using var provider = services.BuildServiceProvider();
var client = provider.GetRequiredService<IHomeAssistantClient>();

// ConnectAsync is optional: the WebSocket connects on first use.
await client.ConnectAsync();
var config = await client.Rest.GetConfigAsync();
var states = await client.GetStatesAsync();

Console.WriteLine($"Home Assistant {config.Version}; {states.Count} entity states");
```

The WebSocket connects lazily when you send a command, subscribe, or call `ConnectAsync`. After its first successful connection, it reconnects automatically. Dispose the dependency-injection provider (or the client when managing it directly) to stop its background work.

## Use the APIs

### REST

Use `client.Rest` to retrieve configuration and entity states or call a service over HTTP:

```csharp
var config = await client.Rest.GetConfigAsync();
var states = await client.Rest.GetStatesAsync();
var state = await client.Rest.GetStateAsync("light.kitchen");

await client.Rest.CallServiceAsync(
    "light",
    "turn_on",
    new { entity_id = "light.kitchen", brightness = 180 });
```

### WebSocket commands and services

Typed extension methods provide common registry, state, service, and configuration commands. Service data and payloads are serialized using snake_case names.

```csharp
var entities = await client.GetEntitiesAsync();
var currentStates = await client.GetStatesAsync();
var wsConfig = await client.GetConfigAsync();

await client.CallServiceAsync(
    "light",
    "turn_on",
    serviceData: new { brightness = 180 },
    target: new HomeAssistant.Client.Models.Services.HomeAssistantServiceTarget(
        EntityId: ["light.kitchen"]));
```

### Registry and integration queries

The extension methods also expose Home Assistant registries and service metadata as typed models:

```csharp
var devices = await client.GetDevicesAsync();
var areas = await client.GetAreasAsync();
var floors = await client.GetFloorsAsync();
var labels = await client.GetLabelsAsync();
var services = await client.GetServicesAsync();

// Pass a scope to query one category group; omit it to combine automation, script, and scene categories.
var automationCategories = await client.GetCategoriesAsync(scope: "automation");
var allCategories = await client.GetCategoriesAsync();

// Filter integrations by domain, or omit the argument to get all entries.
var hueEntries = await client.GetIntegrationsAsync(domain: "hue");
var allIntegrations = await client.GetIntegrationsAsync();

// Replace this with a device ID from the device registry.
var triggers = await client.GetDeviceTriggersAsync("device-registry-id");
```

For an API command without a typed helper, use `SendCommandAsync`:

```csharp
using System.Text.Json;

JsonElement result = await client.SendCommandAsync(
    "get_states",
    cancellationToken: cancellationToken);
```

### Event subscriptions

Subscriptions are asynchronous streams. Dispose them when no longer needed; active subscriptions are restored when the client reconnects. Each subscription buffers up to `SubscriptionChannelCapacity` events and drops the oldest if the consumer falls behind.

```csharp
await using var events = client.SubscribeEvents("state_changed");
await foreach (var item in events.WithCancellation(cancellationToken))
{
    Console.WriteLine(item.EventType);
}
```

For typed state changes or automation triggers, use `SubscribeStateChanges` and `SubscribeTrigger` respectively. The connection state is available through `client.ConnectionState`; observe `ConnectionStateChanged` to react to transitions. On reconnect, state changes may have been missed, so refresh any local state you maintain.

## Configuration

`HomeAssistantOptions` can be passed to `AddHomeAssistantClient` or bound from the `HomeAssistant` configuration section. Its defaults are:

| Option | Default | Description |
| --- | --- | --- |
| `BaseUri` | `http://homeassistant.local:8123` | Home Assistant base URL. HTTPS is automatically mapped to WSS for WebSocket connections. |
| `AccessToken` | Empty | Long-lived access token used by REST and WebSocket APIs. |
| `CommandTimeout` | 30 seconds | Maximum time to connect/authenticate or wait for a command result; zero disables it. |
| `HeartbeatInterval` | 30 seconds | How often to ping the WebSocket; zero disables the heartbeat. |
| `HeartbeatTimeout` | 10 seconds | Maximum time to wait for a heartbeat response. |
| `ReconnectBaseDelay` | 1 second | Initial reconnect delay. |
| `ReconnectMaxDelay` | 30 seconds | Maximum reconnect delay. |
| `ReconnectJitterFactor` | 0.2 | Reconnect delay variation (±20% by default). |
| `SubscriptionChannelCapacity` | 256 | Buffered items per subscription. Oldest items are dropped when full. |

Supervisor options are optional and only needed in an add-on. Configure `HomeAssistantSupervisorOptions` using the `configureSupervisor` argument. The default base URL is `http://supervisor/`; if `SupervisorToken` is empty, the client uses the `SUPERVISOR_TOKEN` environment variable.

Command failures are reported as `HomeAssistantCommandException` with the command type and Home Assistant error code. REST and Supervisor HTTP errors throw `HttpRequestException` with the status code and response details.

## Develop

Open `Serenity.HomeAssistant.slnx` in Visual Studio. CI builds and tests every push. Run the tests locally with:

```shell
dotnet test
```

## Work on a library at the same time

```powershell
pwsh scripts/Use-Library.ps1 Some.Library   # opens Serenity.HomeAssistant.Dev.slnx; open Serenity.HomeAssistant.slnx to go back
```

## Release

```powershell
pwsh scripts/Publish-Release.ps1            # next patch, to the feed in release.json (github)
pwsh scripts/Publish-Release.ps1 nuget.org  # override the feed once
pwsh scripts/Publish-Release.ps1 -Bump minor
```

## New PC

`gh auth login`, clone. If the repo uses your own private packages, run `pwsh scripts/Connect-Feeds.ps1` once.
