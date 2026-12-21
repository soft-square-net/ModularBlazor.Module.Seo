using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using soft.square.net.WebApi.Modules.Seo.Infrastructure;
using soft.square.net.DynamicFields.Rendering;
using soft.square.net.WebApi.Contracts.Publishing;
using soft.square.net.WebApi.Modules.Seo.UseCases;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.Seo.Linking.Rendering;
using soft.square.net.WebApi.Modules.Seo.UseCases.Checks;
using soft.square.net.WebApi.Modules.Seo.UseCases.Links;
using soft.square.net.WebApi.Modules.Seo.UseCases.Policy;
using soft.square.net.WebApi.Modules.Seo.UseCases.Rules;
using soft.square.net.WebApi.Modules.Seo.UseCases.Suggestions;
using soft.square.net.WebApi.Contracts.Keywords;

namespace soft.square.net.WebApi.Modules.Seo.Web.Configurations;

public static class ServiceConfigs
{
    /// <summary>
    /// Everything the module registers, in the module's own container (never the host's): settings, data access, the
    /// services the use cases share, and the mediator with every handler.
    /// </summary>
    public static IServiceCollection AddServiceConfigs(this IServiceCollection services, IConfiguration settings)
    {
        services.Configure<SeoOptions>(settings.GetSection("Seo"));
        services.AddInfrastructureServices();

        // The rules that exist (built-in now; other modules' rules join in wave 3a) and the current policy's reader.
        services.AddSingleton<IRuleCatalog, BuiltInRuleCatalog>();
        services.AddScoped<PolicyReader>();

        // The checks: the page rules, the renderer (DynamicFields' displays), the checker, its kept answers, and the
        // publish check Content asks before publishing (declared in the manifest as "seo").
        foreach (var rule in BuiltInPageRules.All) services.AddSingleton(rule);
        services.AddDynamicFieldsRendering();
        // Wave 6c: the check renders as readers get the page, with keyword links (the body hook) and seo.related (from
        // the module's own index of published posts).
        services.AddSeoRendering();
        services.AddScoped<IndexedRelatedPosts>();
        services.AddScoped<IRelatedPostSource>(sp => sp.GetRequiredService<IndexedRelatedPosts>());
        services.AddMemoryCache();
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<PostChecker>();
        services.AddScoped<IPublishCheck, SeoPublishCheck>();

        // The link graph, the index of published posts and the cornerstones, kept from Content's events (the same
        // patterns are the manifest's Subscriptions).
        services.AddScoped<PostIndexer>();
        foreach (var pattern in SeoEvents.Subscriptions)
            services.AddIntegrationHandler<PostIndexHandler>(pattern);
        // MD3: a file withdrawn from a live post refreshes the sitemaps and feeds and purges a CDN (after the index).
        services.AddIntegrationHandler<soft.square.net.WebApi.Modules.Seo.UseCases.Site.WithdrawnAssetHandler>(
            soft.square.net.Content.Contracts.ContentEventTypes.PostUpdated);

        // Search engines are told about the same events (IndexNow, Google's Search Console): after the link graph's handler.
        foreach (var pattern in SeoEvents.Subscriptions)
            services.AddIntegrationHandler<soft.square.net.WebApi.Modules.Seo.UseCases.Notify.NotifyEventHandler>(pattern);

        // Wave 7b: the keyword suggestions. The cheap sources are this module's providers of the platform's
        // IKeywordSuggester (declared in the manifest); the service asks every module's through the host's
        // IKeywordSuggesters, merges and keeps the answers.
        services.AddScoped<SuggestionInputs>();
        services.AddScoped<ConceptNames>();
        services.AddScoped<IKeywordSuggester, TextMatchSuggester>();
        services.AddScoped<IKeywordSuggester, UsedTogetherSuggester>();
        services.AddScoped<IKeywordSuggester, SectionSuggester>();
        services.AddScoped<KeywordSuggestionService>();

        services.AddMediatorSourceGen();
        return services;
    }
}
