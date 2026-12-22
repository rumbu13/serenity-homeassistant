using System.Net.Http.Headers;
using HomeAssistant.Client;
using HomeAssistant.Client.Configuration;
using HomeAssistant.Client.Transport;
using Microsoft.Extensions.Options;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>Registers the Home Assistant clients.</summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="IHomeAssistantClient"/>, <see cref="IHomeAssistantRestClient"/> and <see cref="IHomeAssistantSupervisorClient"/> as singletons,
    /// plus the named HTTP clients they use.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configureHomeAssistant">Configures <see cref="HomeAssistantOptions"/>, e.g. by binding the <c>HomeAssistant</c> section.</param>
    /// <param name="configureSupervisor">Configures <see cref="HomeAssistantSupervisorOptions"/>; only needed inside an add-on.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddHomeAssistantClient(
        this IServiceCollection services,
        Action<HomeAssistantOptions>? configureHomeAssistant = null,
        Action<HomeAssistantSupervisorOptions>? configureSupervisor = null
    )
    {
        ArgumentNullException.ThrowIfNull(services);

        OptionsBuilder<HomeAssistantOptions> haOptions =
            services.AddOptions<HomeAssistantOptions>();
        if (configureHomeAssistant is not null)
        {
            haOptions.Configure(configureHomeAssistant);
        }

        OptionsBuilder<HomeAssistantSupervisorOptions> supervisorOptions =
            services.AddOptions<HomeAssistantSupervisorOptions>();
        if (configureSupervisor is not null)
        {
            supervisorOptions.Configure(configureSupervisor);
        }

        services.AddHttpClient(HomeAssistantHttp.RestClientName, (provider, http) =>
        {
            HomeAssistantOptions options = provider
                .GetRequiredService<IOptions<HomeAssistantOptions>>()
                .Value;
            http.BaseAddress = options.BaseUri;
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
                "Bearer",
                options.AccessToken
            );
        });

        services.AddHttpClient(HomeAssistantHttp.SupervisorClientName, (provider, http) =>
        {
            HomeAssistantSupervisorOptions options = provider
                .GetRequiredService<IOptions<HomeAssistantSupervisorOptions>>()
                .Value;
            http.BaseAddress = options.BaseUri;

            string? token = string.IsNullOrWhiteSpace(options.SupervisorToken)
                ? Environment.GetEnvironmentVariable("SUPERVISOR_TOKEN")
                : options.SupervisorToken;

            if (!string.IsNullOrWhiteSpace(token))
            {
                http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
                    "Bearer",
                    token
                );
            }
        });

        services.AddSingleton<IHomeAssistantRestClient, HomeAssistantRestClient>();
        services.AddSingleton<IHomeAssistantSupervisorClient, HomeAssistantSupervisorClient>();
        services.AddSingleton<IHomeAssistantClient, HomeAssistantWebSocketClient>();

        return services;
    }
}
