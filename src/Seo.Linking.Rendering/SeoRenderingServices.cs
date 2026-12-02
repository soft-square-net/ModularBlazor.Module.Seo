using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using soft.square.net.DynamicFields.Rendering;

namespace soft.square.net.Seo.Linking.Rendering;

/// <summary>Registering Module.Seo's parts of a rendered page in a host that renders posts with DynamicFields.Rendering.</summary>
public static class SeoRenderingServices
{
    /// <summary>
    /// The scoped <see cref="SeoRenderScope"/> and the keyword-link hook (<see cref="KeywordLinkProcessor"/>), which every
    /// render through <c>DisplayPageRenderer</c> or <c>&lt;FieldDisplay&gt;</c> then runs. Before rendering a post, the host
    /// sets <see cref="SeoRenderScope.KeywordLinks"/> (<see cref="KeywordLinkRequests.FromPublicPost"/> for Content's public
    /// post) and <see cref="SeoRenderScope.PostId"/>. Loading this assembly also registers the <c>seo.related</c> node.
    /// </summary>
    public static IServiceCollection AddSeoRendering(this IServiceCollection services)
    {
        services.TryAddScoped<SeoRenderScope>();
        services.AddRichTextProcessor<KeywordLinkProcessor>();
        return services;
    }

    /// <summary>
    /// <c>seo.related</c>'s posts from Module.Seo's API (<c>GET /api/seo/related</c>), through the named HttpClient
    /// <paramref name="httpClient"/> the host configures (the gateway's address and the tenant header).
    /// </summary>
    public static IServiceCollection AddSeoRelatedPosts(this IServiceCollection services, string httpClient)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(httpClient);
        services.TryAddScoped<IRelatedPostSource>(sp => new HttpRelatedPostSource(sp.GetRequiredService<IHttpClientFactory>(), httpClient));
        return services;
    }
}
