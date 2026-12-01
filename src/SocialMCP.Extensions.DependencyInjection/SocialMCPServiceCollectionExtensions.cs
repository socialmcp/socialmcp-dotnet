using Microsoft.Extensions.Options;
using SocialMCP;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>Registers the SocialMCP client.</summary>
public static class SocialMCPServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="SocialMCPClient"/> as a typed client on <c>IHttpClientFactory</c>, so its
    /// connections are pooled and recycled for you. Without <paramref name="configure"/>, the API key comes from
    /// <c>SOCIALMCP_API_KEY</c>.
    /// </summary>
    /// <example>
    /// <code>
    /// builder.Services.AddSocialMCP(o => o.ApiKey = builder.Configuration["SocialMCP:ApiKey"]);
    /// </code>
    /// </example>
    /// <returns>The <see cref="IHttpClientBuilder"/>, to add handlers or configure the primary handler.</returns>
    public static IHttpClientBuilder AddSocialMCP(this IServiceCollection services, Action<SocialMCPClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        var options = services.AddOptions<SocialMCPClientOptions>();
        if (configure is not null) options.Configure(configure);

        return services
            .AddHttpClient(nameof(SocialMCPClient))
            // The client times out each attempt itself (SocialMCPClientOptions.Timeout) and retries.
            .ConfigureHttpClient(http => http.Timeout = Timeout.InfiniteTimeSpan)
            .AddTypedClient((http, provider) =>
                new SocialMCPClient(http, provider.GetRequiredService<IOptions<SocialMCPClientOptions>>().Value));
    }
}
