using soft.square.net.WebApi.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modules.Seo.UseCases.Policy;

namespace soft.square.net.WebApi.Modules.Seo.Infrastructure.Data;

/// <summary>
/// Gives every tenant the module serves a stored policy: the starter policy as version 1
/// (<see cref="StarterPolicySeeder"/>). The host runs it for every active tenant when the module loads, and for a
/// tenant when it is added or re-activated, after the migrations (it is registered after them) and before the module
/// serves that tenant. When another replica seeded the same tenant first, its version 1 stands. A policy seeded before
/// wave 3a then gets the starter limits per language as its next version, once (<see cref="StarterPolicyUpgrader"/>), and
/// one saved before phase 2 the keyword link settings (<see cref="LinkingPolicyUpgrader"/>), and one saved before phase 3
/// the site settings (<see cref="SitePolicyUpgrader"/>).
/// </summary>
public sealed class StarterPolicyInitializer(IServiceProvider services, ILogger<StarterPolicyInitializer> log) : ITenantInitializer
{
    public async Task InitializeAsync(TenantInfo tenant, CancellationToken ct)
    {
        await using var scope = services.CreateTenantScope(tenant);
        var seeder = scope.ServiceProvider.GetRequiredService<StarterPolicySeeder>();
        try
        {
            if (await seeder.SeedAsync(ct)) log.LogInformation("Saved the starter SEO policy as version 1 for tenant {Tenant}", tenant.Id);
        }
        catch (DbUpdateException)
        {
            // Another replica saved version 1 at the same time (the unique tenant index refused this one): fine.
            // Anything else fails the initialization, which the host retries on the tenant's next request.
            if (!await HasPolicyAsync(tenant, ct)) throw;
        }

        // A policy seeded before wave 3a gets the starter limits per language, once (StarterPolicyUpgrader).
        await using var upgrade = services.CreateTenantScope(tenant);
        try
        {
            if (await upgrade.ServiceProvider.GetRequiredService<StarterPolicyUpgrader>().UpgradeAsync(ct) is { } version)
                log.LogInformation("Saved the starter limits per language as SEO policy version {Version} for tenant {Tenant}", version, tenant.Id);
        }
        catch (DbUpdateException)
        {
            // Another replica upgraded, or an editor saved, at the same time (the policy's version is a concurrency
            // token): the next activation looks again.
        }

        // A policy saved before phase 2 gets the keyword link settings, once (LinkingPolicyUpgrader).
        await using var linking = services.CreateTenantScope(tenant);
        try
        {
            if (await linking.ServiceProvider.GetRequiredService<LinkingPolicyUpgrader>().UpgradeAsync(ct) is { } version)
                log.LogInformation("Saved the keyword link settings as SEO policy version {Version} for tenant {Tenant}", version, tenant.Id);
        }
        catch (DbUpdateException)
        {
            // As above: someone saved at the same time; the next activation looks again.
        }
        catch (DomainException ex)
        {
            // The stored policy no longer passes validation: it reads with the starter settings until an editor saves it.
            log.LogWarning(ex, "Could not add the keyword link settings to the SEO policy of tenant {Tenant}", tenant.Id);
        }

        // A policy saved before phase 3 gets the site settings and the tag pages' path, once (SitePolicyUpgrader).
        await using var site = services.CreateTenantScope(tenant);
        try
        {
            if (await site.ServiceProvider.GetRequiredService<SitePolicyUpgrader>().UpgradeAsync(ct) is { } version)
                log.LogInformation("Saved the site settings as SEO policy version {Version} for tenant {Tenant}", version, tenant.Id);
        }
        catch (DbUpdateException)
        {
            // As above: someone saved at the same time; the next activation looks again.
        }
        catch (DomainException ex)
        {
            log.LogWarning(ex, "Could not add the site settings to the SEO policy of tenant {Tenant}", tenant.Id);
        }
    }

    private async Task<bool> HasPolicyAsync(TenantInfo tenant, CancellationToken ct)
    {
        await using var scope = services.CreateTenantScope(tenant);
        return await scope.ServiceProvider.GetRequiredService<SeoDbContext>().Policies.AnyAsync(ct);
    }
}
