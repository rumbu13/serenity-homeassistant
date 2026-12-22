using System.Net.Http.Json;
using System.Text.Json;
using HomeAssistant.Client.Models.Supervisor;
using HomeAssistant.Client.Serialization;

namespace HomeAssistant.Client.Transport;

/// <summary><see cref="IHomeAssistantSupervisorClient"/> over <see cref="IHttpClientFactory"/>.</summary>
/// <param name="httpClientFactory">Creates the named Supervisor client (base address and token configured at registration).</param>
public sealed class HomeAssistantSupervisorClient(IHttpClientFactory httpClientFactory)
    : IHomeAssistantSupervisorClient
{
    /// <inheritdoc/>
    public Task<SupervisorInfo> GetInfoAsync(CancellationToken cancellationToken = default) =>
        SendRawAsync<SupervisorInfo>(HttpMethod.Get, "/info", body: null, cancellationToken);

    /// <inheritdoc/>
    public Task<SupervisorCoreInfo> GetCoreInfoAsync(
        CancellationToken cancellationToken = default
    ) =>
        SendRawAsync<SupervisorCoreInfo>(
            HttpMethod.Get,
            "/core/info",
            body: null,
            cancellationToken
        );

    /// <inheritdoc/>
    public Task<SupervisorAddonInfo> GetSelfAddonInfoAsync(
        CancellationToken cancellationToken = default
    ) =>
        SendRawAsync<SupervisorAddonInfo>(
            HttpMethod.Get,
            "/addons/self/info",
            body: null,
            cancellationToken
        );

    /// <inheritdoc/>
    public async Task<TResponse> SendRawAsync<TResponse>(
        HttpMethod method,
        string relativePath,
        object? body = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(method);
        ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);

        using HttpRequestMessage request = new(method, relativePath.TrimStart('/'));
        if (body is not null)
        {
            request.Content = JsonContent.Create(
                body,
                options: HomeAssistantJson.SerializerOptions
            );
        }

        HttpClient http = httpClientFactory.CreateClient(HomeAssistantHttp.SupervisorClientName);
        using HttpResponseMessage response = await http.SendAsync(request, cancellationToken)
            .ConfigureAwait(false);
        await HomeAssistantHttp
            .EnsureSuccessAsync(response, cancellationToken)
            .ConfigureAwait(false);

        // Read once; most endpoints wrap the payload as {"result": "ok", "data": ...}, a few return it bare.
        using JsonDocument document = await JsonDocument
            .ParseAsync(
                await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false),
                cancellationToken: cancellationToken
            )
            .ConfigureAwait(false);

        JsonElement root = document.RootElement;
        JsonElement payload = root;

        if (
            root.ValueKind == JsonValueKind.Object
            && root.TryGetProperty("result", out JsonElement result)
            && result.ValueKind == JsonValueKind.String
        )
        {
            if (!string.Equals(result.GetString(), "ok", StringComparison.OrdinalIgnoreCase))
            {
                string? message = root.TryGetProperty("message", out JsonElement m)
                    ? m.GetString()
                    : null;
                throw new InvalidOperationException(
                    $"The Supervisor API returned '{result.GetString()}' for '{relativePath}': {message}"
                );
            }

            payload = root.TryGetProperty("data", out JsonElement data) ? data : default;
        }

        if (payload.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
        {
            throw new InvalidOperationException(
                $"Empty response from Supervisor endpoint '{relativePath}'."
            );
        }

        return payload.Deserialize<TResponse>(HomeAssistantJson.SerializerOptions)
            ?? throw new InvalidOperationException(
                $"Failed to deserialize the Supervisor response from '{relativePath}' into {typeof(TResponse).Name}."
            );
    }
}
