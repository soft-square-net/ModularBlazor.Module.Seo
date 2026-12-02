using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using soft.square.net.WebApi.Modules.Seo.Infrastructure;
using soft.square.net.WebApi.Modules.Seo.UseCases;
using soft.square.net.WebApi.Modules.Seo.UseCases.Policy;
using soft.square.net.WebApi.Modules.Seo.UseCases.Rules;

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

        services.AddMediatorSourceGen();
        return services;
    }
}
