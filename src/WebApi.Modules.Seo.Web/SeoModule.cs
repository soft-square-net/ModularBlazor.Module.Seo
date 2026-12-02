using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using soft.square.net.WebApi.Contracts;
using soft.square.net.WebApi.Modules.Seo.Web.Configurations;

namespace soft.square.net.WebApi.Modules.Seo.Web;

/// <summary>
/// The SEO module: its manifest (id, name, version, route prefix, default settings, permissions) and its services.
/// Phase 1, wave 2c: the tenant's <b>SEO policy</b> (which page rules warn or block publishing, with their limits, per
/// post kind and language; versioned) and its <b>publication profile</b> per language. The checks and the publish
/// check provider come in wave 3a, the SEO panel in 4a (docs/rollout.md).
/// This is the composition root (the Ardalis template's Program.cs): the runtime creates it, reads the manifest and
/// calls <see cref="ConfigureServices"/> on the module's own container; the endpoints are in <see cref="SeoRoutes"/>,
/// mapped under <c>/api/seo</c>. Tenant data, schema "seo".
/// </summary>
public sealed class SeoModule : IRuntimeModule
{
    public ModuleManifest Manifest { get; } = new("seo", "SEO", "0.1.0", "seo")
    {
        Description = "SEO for the newsroom: the tenant's SEO policy (rules that warn or block publishing, per post kind and language) and its publication profile.",
        DefaultSettings = new Dictionary<string, string?> { ["Seo:MaxPageSize"] = "100" },
        Permissions = SeoPermissions.All,
        // Integration event patterns this module handles: none yet (Content's events come with the address index).
        Subscriptions = SeoEvents.Subscriptions
    };

    public void ConfigureServices(IServiceCollection services, IConfiguration settings) => services.AddServiceConfigs(settings);
}
