using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using soft.square.net.WebApi.Contracts;
using soft.square.net.WebApi.Contracts.Providers;
using soft.square.net.WebApi.Modules.Seo.UseCases.Checks;
using soft.square.net.WebApi.Modules.Seo.UseCases.Suggestions;
using soft.square.net.WebApi.Modules.Seo.Web.Configurations;

namespace soft.square.net.WebApi.Modules.Seo.Web;

/// <summary>
/// The SEO module: its manifest (id, name, version, route prefix, default settings, permissions) and its services.
/// Phase 1, wave 2c: the tenant's <b>SEO policy</b> (which page rules warn or block publishing, with their limits, per
/// post kind and language; versioned) and its <b>publication profile</b> per language. Wave 3a: the <b>checks</b>
/// (<c>POST /api/seo/check</c>, the built-in page rules on the post's rendered page) and the <b>publish check</b>
/// Content asks before publishing. The SEO panel comes in 4a (docs/rollout.md).
/// This is the composition root (the Ardalis template's Program.cs): the runtime creates it, reads the manifest and
/// calls <see cref="ConfigureServices"/> on the module's own container; the endpoints are in <see cref="SeoRoutes"/>,
/// mapped under <c>/api/seo</c>. Tenant data, schema "seo".
/// </summary>
public sealed class SeoModule : IRuntimeModule
{
    public ModuleManifest Manifest { get; } = new("seo", "SEO", "0.1.0", "seo")
    {
        Description = "SEO for the newsroom: the tenant's SEO policy (rules that warn or block publishing, per post kind and language), its publication profile, and the checks of each post's page before it is published.",
        DefaultSettings = new Dictionary<string, string?>
        {
            ["Seo:MaxPageSize"] = "100", ["Seo:ApiBaseUrl"] = "http://localhost:5080", ["Seo:PublicBaseUrl"] = "", ["Seo:CheckCacheMinutes"] = "5",
            ["Seo:Tournaments:Enabled"] = "true", ["Seo:Tournaments:PathPrefix"] = "tournaments", ["Seo:Tournaments:MaxTournaments"] = "5000",
            ["Seo:RealEstate:Enabled"] = "true", ["Seo:RealEstate:PathPrefix"] = "properties", ["Seo:RealEstate:MaxListings"] = "5000"
        },
        Permissions = SeoPermissions.All,
        // Integration event patterns this module handles: Content's publication events, for the link graph (wave 6c).
        Subscriptions = SeoEvents.Subscriptions,
        // Content asks it before publishing a post version (IPublishCheck, registered in the module's services); the
        // keyword suggestions' cheap sources (IKeywordSuggester, wave 7b), which any module asking IKeywordSuggesters gets.
        Providers =
        [
            new ModuleProvider(ProviderContracts.PublishCheck, SeoPublishCheck.ProviderKey),
            new ModuleProvider(ProviderContracts.KeywordSuggester, TextMatchSuggester.ProviderKey),
            new ModuleProvider(ProviderContracts.KeywordSuggester, UsedTogetherSuggester.ProviderKey),
            new ModuleProvider(ProviderContracts.KeywordSuggester, SectionSuggester.ProviderKey)
        ]
    };

    public void ConfigureServices(IServiceCollection services, IConfiguration settings) => services.AddServiceConfigs(settings);
}
