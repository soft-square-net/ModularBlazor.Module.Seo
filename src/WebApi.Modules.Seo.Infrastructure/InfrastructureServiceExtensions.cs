using Microsoft.Extensions.DependencyInjection;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Data;
using soft.square.net.DynamicFields.Rendering.Catalog;
using soft.square.net.WebApi.Modules.Seo.Infrastructure.Data;
using soft.square.net.WebApi.Modules.Seo.Infrastructure.Http;
using soft.square.net.WebApi.Modules.Seo.Infrastructure.Notify;
using soft.square.net.WebApi.Modules.Seo.UseCases.Notify;
using Microsoft.Extensions.Hosting;
using soft.square.net.WebApi.Modules.Seo.UseCases.Checks;
using soft.square.net.WebApi.Modules.Seo.UseCases.Links;
using soft.square.net.WebApi.Modules.Seo.UseCases.Policy;
using soft.square.net.WebApi.Modules.Seo.UseCases.Site;
using soft.square.net.WebApi.Modules.Seo.UseCases.Suggestions;

namespace soft.square.net.WebApi.Modules.Seo.Infrastructure;

public static class InfrastructureServiceExtensions
{
    /// <summary>
    /// The module's data access, in the module's own container: the tenant DbContext, and through it
    /// <c>IRepository&lt;T&gt;</c> / <c>IReadRepository&lt;T&gt;</c> for every aggregate root (SeoPolicy) and the
    /// domain event dispatcher. The connection comes from the tenant, so there is no connection string here.
    /// <para>Integration events: <c>IIntegrationEvents</c> (publish through the outbox), the after-commit sender, the
    /// outbox sweeper and the inbox the host delivers subscribed events to. All in the module's container, so they stop
    /// with the module.</para>
    /// <para>The checks' clients for the other modules (Http/), over the gateway.</para>
    /// </summary>
    public static IServiceCollection AddInfrastructureServices(this IServiceCollection services)
    {
        services.AddTenantDbContext<SeoDbContext>();
        services.AddIntegrationEvents<SeoDbContext>(o => o.Source = "seo");
        services.AddScoped<IPolicyHistory, PolicyHistory>();
        services.AddScoped<ILinkGraphStore, LinkGraphStore>();
        services.AddScoped<ISuggestionStore, SuggestionStore>();

        // After AddTenantDbContext's migration initializer: the host runs tenant initializers in registration order.
        services.AddScoped<StarterPolicySeeder>();
        services.AddScoped<StarterPolicyUpgrader>();
        services.AddScoped<LinkingPolicyUpgrader>();
        services.AddScoped<SitePolicyUpgrader>();
        services.AddSingleton<ITenantInitializer, StarterPolicyInitializer>();

        // The checks read the post (Content), its fields and displays (DynamicFields) and its images (Storage) through
        // the gateway, as the caller.
        services.AddHttpContextAccessor();
        services.AddHttpClient(SeoGateway.ClientName, http => http.Timeout = TimeSpan.FromSeconds(20));
        services.AddScoped<SeoGateway>();
        services.AddScoped<IPostSource, ContentPostSource>();
        services.AddScoped<IRenderCatalogSource, GatewayRenderCatalogSource>();
        services.AddScoped<IImageSource, StorageImageSource>();
        // What a post lacks for its kind's rich result: DynamicFields' requirements (rich-result-complete).
        services.AddScoped<IRichResultSource, GatewayRichResultSource>();
        services.AddScoped<ISeoDefaultsSource, GatewaySeoDefaultsSource>();
        // The check's keyword links read the post's concepts from Keywords, as the caller.
        services.AddScoped<IConceptSource, KeywordsConceptSource>();
        // The keyword suggestions' text match and the "a strong match left out" rule read the tenant's concepts (wave 7b).
        services.AddScoped<IConceptDirectory, KeywordsConceptDirectory>();
        // The link graph reads published posts and their pages as readers get them (anonymous, the event's tenant).
        services.AddScoped<IPublishedPostSource, ContentPublishedPostSource>();

        // The site's files and answers (phase 3): robots.txt and tdmrep.json (9c); the sitemaps, feeds and llms.txt (10b),
        // from Content's public lists (anonymous, the request's tenant). robots.txt lists the sitemaps in this order.
        services.AddSingleton<SiteIndexing>();
        services.AddScoped<ISiteLists, ContentSiteLists>();
        services.AddScoped<ISiteTournaments, TournamentSiteList>();
        services.AddScoped<ISiteListings, RealEstateSiteList>();
        services.AddSingleton<SiteCacheEpochs>();
        services.AddScoped<SiteCatalog>();
        services.AddScoped<SitemapPlan>();
        services.AddScoped<ISiteFile, RobotsFile>();
        services.AddScoped<ISiteFile, TdmRepFile>();
        services.AddScoped<ISiteFile, SitemapIndexFile>();
        services.AddScoped<ISiteFile, NewsSitemapFile>();
        services.AddScoped<ISiteFile, SitemapPartFile>();
        services.AddScoped<ISiteFile, FeedFile>();
        services.AddScoped<ISiteFile, LlmsTxtFile>();

        // Telling search engines when a post changes: IndexNow, Google's Search Console API and (off by default) its
        // Indexing API. The queue and log are the module's tables; the job sends them in the background, per tenant.
        services.AddHttpClient(IndexNowEngine.ClientName, http => http.Timeout = TimeSpan.FromSeconds(30));
        services.AddSingleton<INotifySecrets, VaultNotifySecrets>();
        services.AddScoped<NotifySettingsReader>();
        services.AddScoped<NotifyRecorder>();
        services.AddScoped<NotifySender>();
        services.AddScoped<INotifyEngine, IndexNowEngine>();
        services.AddScoped<INotifyEngine, SearchConsoleEngine>();
        services.AddScoped<INotifyEngine, IndexingApiEngine>();
        services.AddScoped<ISiteFile, IndexNowKeyFile>();
        services.AddSingleton<NotifyTenants>();
        services.AddSingleton<ITenantInitializer>(sp => sp.GetRequiredService<NotifyTenants>());
        services.AddSingleton<INotifyLock, TenantDatabaseNotifyLock>();
        services.AddSingleton<NotifyClock>();
        services.AddHostedService(sp => sp.GetRequiredService<NotifyClock>());
        return services;
    }
}
