using System.Net.Http.Json;
using HomeAssistant.Client.Models;
using HomeAssistant.Client.Serialization;

namespace HomeAssistant.Client.Transport;

/// <summary><see cref="IHomeAssistantRestClient"/> over <see cref="IHttpClientFactory"/>.</summary>
/// <remarks>
/// A new <see cref="HttpClient"/> is created per request from the named client registered by
/// <c>AddHomeAssistantClient</c>, so this class can be a singleton without pinning one connection forever.
/// </remarks>
/// <param name="httpClientFactory">Creates the named REST client (base address and token configured at registration).</param>
public sealed class HomeAssistantRestClient(IHttpClientFactory httpClientFactory)
    : IHomeAssistantRestClient
{
    /// <inheritdoc/>
    public Task<HomeAssistantConfig> GetConfigAsync(
        CancellationToken cancellationToken = default
    ) => GetAsync<HomeAssistantConfig>("/api/config", cancellationToken);

    /// <inheritdoc/>
    public Task<IReadOnlyList<HomeAssistantEntityState>> GetStatesAsync(
        CancellationToken cancellationToken = default
    ) => GetAsync<IReadOnlyList<HomeAssistantEntityState>>("/api/states", cancellationToken);

    /// <inheritdoc/>
    public Task<HomeAssistantEntityState> GetStateAsync(
        string entityId,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(entityId);
        return GetAsync<HomeAssistantEntityState>(
            $"/api/states/{Uri.EscapeDataString(entityId)}",
            cancellationToken
        );
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<HomeAssistantEntityState>> CallServiceAsync(
        string domain,
        string service,
        object? serviceData = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(domain);
        ArgumentException.ThrowIfNullOrWhiteSpace(service);

        string path =
            $"/api/services/{Uri.EscapeDataString(domain)}/{Uri.EscapeDataString(service)}";
        HttpClient http = httpClientFactory.CreateClient(HomeAssistantHttp.RestClientName);

        using HttpResponseMessage response = await http.PostAsJsonAsync(
                path,
                serviceData ?? new { },
                HomeAssistantJson.SerializerOptions,
                cancellationToken
            )
            .ConfigureAwait(false);

        await HomeAssistantHttp
            .EnsureSuccessAsync(response, cancellationToken)
            .ConfigureAwait(false);
        return await response
            .Content.ReadFromJsonAsync<IReadOnlyList<HomeAssistantEntityState>>(
                HomeAssistantJson.SerializerOptions,
                cancellationToken
            )
            .ConfigureAwait(false)
            ?? [];
    }

    private async Task<T> GetAsync<T>(string path, CancellationToken cancellationToken)
    {
        HttpClient http = httpClientFactory.CreateClient(HomeAssistantHttp.RestClientName);

        using HttpResponseMessage response = await http.GetAsync(path, cancellationToken)
            .ConfigureAwait(false);
        await HomeAssistantHttp
            .EnsureSuccessAsync(response, cancellationToken)
            .ConfigureAwait(false);
        return await HomeAssistantHttp
            .ReadAsync<T>(response, path, cancellationToken)
            .ConfigureAwait(false);
    }
}
