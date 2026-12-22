using System.Text.Json;
using HomeAssistant.Client;
using HomeAssistant.Client.Configuration;
using HomeAssistant.Client.Models;
using HomeAssistant.Client.Models.Supervisor;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Serenity.HomeAssistant.Tests;

public sealed class ClientTests
{
    [Fact]
    public async Task RestClient_gets_config_and_sends_authorization_header()
    {
        await using MockHomeAssistantServer server = new();
        await using ServiceProvider provider = CreateProvider(server);

        HomeAssistantConfig config = await provider
            .GetRequiredService<IHomeAssistantRestClient>()
            .GetConfigAsync();
        HttpRequestRecord request = await server
            .ReadHttpRequestAsync()
            .WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal("2026.1.0", config.Version);
        Assert.Equal("GET", request.Method);
        Assert.Equal("/api/config", request.RawUrl);
        Assert.Equal("Bearer test-access-token", request.Authorization);
    }

    [Fact]
    public async Task RestClient_calls_service_with_snake_case_json()
    {
        await using MockHomeAssistantServer server = new();
        await using ServiceProvider provider = CreateProvider(server);

        IReadOnlyList<HomeAssistantEntityState> states = await provider
            .GetRequiredService<IHomeAssistantRestClient>()
            .CallServiceAsync(
                "light",
                "turn_on",
                new { entityId = "light.kitchen", transitionSeconds = 2 }
            );
        HttpRequestRecord request = await server
            .ReadHttpRequestAsync()
            .WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal("light.kitchen", Assert.Single(states).EntityId);
        Assert.Equal("POST", request.Method);
        Assert.Equal("/api/services/light/turn_on", request.RawUrl);
        Assert.Equal("Bearer test-access-token", request.Authorization);

        using JsonDocument body = JsonDocument.Parse(request.Body);
        Assert.Equal("light.kitchen", body.RootElement.GetProperty("entity_id").GetString());
        Assert.Equal(2, body.RootElement.GetProperty("transition_seconds").GetInt32());
    }

    [Fact]
    public async Task RestClient_surfaces_http_status_and_error_body()
    {
        await using MockHomeAssistantServer server = new() { ConfigStatusCode = 503 };
        await using ServiceProvider provider = CreateProvider(server);

        HttpRequestException error = await Assert.ThrowsAsync<HttpRequestException>(() =>
            provider.GetRequiredService<IHomeAssistantRestClient>().GetConfigAsync()
        );
        HttpRequestRecord request = await server
            .ReadHttpRequestAsync()
            .WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(System.Net.HttpStatusCode.ServiceUnavailable, error.StatusCode);
        Assert.Contains("Home Assistant mock error", error.Message, StringComparison.Ordinal);
        Assert.Equal("/api/config", request.RawUrl);
    }

    [Fact]
    public async Task SupervisorClient_unwraps_response_envelope_and_sends_authorization()
    {
        await using MockHomeAssistantServer server = new();
        await using ServiceProvider provider = CreateProvider(server);

        SupervisorInfo info = await provider
            .GetRequiredService<IHomeAssistantSupervisorClient>()
            .GetInfoAsync();
        HttpRequestRecord request = await server
            .ReadHttpRequestAsync()
            .WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal("1.2.3", info.Version);
        Assert.True(info.Healthy);
        Assert.Equal("GET", request.Method);
        Assert.Equal("/info", request.RawUrl);
        Assert.Equal("Bearer test-supervisor-token", request.Authorization);
    }

    [Fact]
    public async Task WebSocketClient_authenticates_and_deserializes_command_result()
    {
        await using MockHomeAssistantServer server = new();
        await using ServiceProvider provider = CreateProvider(server);
        IHomeAssistantClient client = provider.GetRequiredService<IHomeAssistantClient>();

        await client.ConnectAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
        IReadOnlyList<HomeAssistantEntityState> states = await client
            .SendCommandAsync<IReadOnlyList<HomeAssistantEntityState>>(
                "get_states",
                new { includeAttributes = true }
            )
            .AsTask()
            .WaitAsync(TimeSpan.FromSeconds(5));
        JsonElement command = await server
            .ReadWebSocketCommandAsync()
            .WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(HomeAssistantConnectionState.Connected, client.ConnectionState);
        Assert.Equal(
            "test-access-token",
            await server.AccessToken.WaitAsync(TimeSpan.FromSeconds(5))
        );
        Assert.Equal("light.kitchen", Assert.Single(states).EntityId);
        Assert.Equal("get_states", command.GetProperty("type").GetString());
        Assert.True(command.GetProperty("include_attributes").GetBoolean());
    }

    [Fact]
    public async Task WebSocketClient_delivers_subscribed_events()
    {
        await using MockHomeAssistantServer server = new();
        await using ServiceProvider provider = CreateProvider(server);
        IHomeAssistantClient client = provider.GetRequiredService<IHomeAssistantClient>();
        await using IHomeAssistantSubscription<HomeAssistantEvent> subscription =
            client.SubscribeEvents("test_event");
        await using IAsyncEnumerator<HomeAssistantEvent> events = subscription.GetAsyncEnumerator();

        Task<bool> nextEvent = events.MoveNextAsync().AsTask();
        JsonElement command = await server
            .ReadWebSocketCommandAsync()
            .WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal("subscribe_events", command.GetProperty("type").GetString());
        Assert.Equal("test_event", command.GetProperty("event_type").GetString());

        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(5));
        while (!nextEvent.IsCompleted)
        {
            await server.SendEventAsync(
                command.GetProperty("id").GetInt64(),
                new { event_type = "test_event", data = new { value = 42 } },
                timeout.Token
            );
            await Task.Delay(TimeSpan.FromMilliseconds(5), timeout.Token);
        }

        Assert.True(await nextEvent);
        Assert.Equal("test_event", events.Current.EventType);
        Assert.NotNull(events.Current.Data);
        Assert.Equal(42, events.Current.Data.Value.GetProperty("value").GetInt32());
    }

    [Fact]
    public async Task WebSocketClient_preserves_server_command_errors()
    {
        await using MockHomeAssistantServer server = new();
        await using ServiceProvider provider = CreateProvider(server);
        IHomeAssistantClient client = provider.GetRequiredService<IHomeAssistantClient>();

        HomeAssistantCommandException error =
            await Assert.ThrowsAsync<HomeAssistantCommandException>(async () =>
                await client
                    .SendCommandAsync("test_failure")
                    .AsTask()
                    .WaitAsync(TimeSpan.FromSeconds(5))
            );

        Assert.Equal("test_failure", error.CommandType);
        Assert.Equal("invalid_format", error.Code);
        Assert.Contains("Mock command rejected", error.Message, StringComparison.Ordinal);
        Assert.Equal(
            "test_failure",
            (await server.ReadWebSocketCommandAsync().WaitAsync(TimeSpan.FromSeconds(5)))
                .GetProperty("type")
                .GetString()
        );
    }

    private static ServiceProvider CreateProvider(MockHomeAssistantServer server)
    {
        ServiceCollection services = new();
        services.AddLogging();
        services.AddHomeAssistantClient(
            options =>
            {
                options.BaseUri = server.BaseUri;
                options.AccessToken = "test-access-token";
                options.HeartbeatInterval = TimeSpan.Zero;
                options.CommandTimeout = TimeSpan.FromSeconds(5);
            },
            options =>
            {
                options.BaseUri = server.BaseUri;
                options.SupervisorToken = "test-supervisor-token";
            }
        );

        return services.BuildServiceProvider();
    }
}
