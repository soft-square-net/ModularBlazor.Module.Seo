using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Modules.Seo.Core.PolicyAggregate.Specifications;
using soft.square.net.WebApi.Modules.Seo.UseCases.Rules;

namespace soft.square.net.WebApi.Modules.Seo.UseCases.Policy;

/// <summary>
/// Saves the starter policy as version 1 of a tenant that has no policy yet, saved by <see cref="SeoPolicy.StarterActor"/>,
/// and announces it like any save. Runs when the module is activated for a tenant (Infrastructure's tenant
/// initializer, after the migrations); a tenant that already has a policy is left alone.
/// </summary>
public sealed class StarterPolicySeeder(IRepository<SeoPolicy> policies, IRuleCatalog catalog, IIntegrationEvents events, TimeProvider clock)
{
    public const string Comment = "The starter policy";

    /// <summary>True when it saved version 1; false when the tenant already had a policy.</summary>
    public async Task<bool> SeedAsync(CancellationToken ct)
    {
        if (await policies.AnyAsync(new CurrentPolicySpec(), ct)) return false;

        var now = clock.GetUtcNow();
        var policy = SeoPolicy.Create(StarterPolicy.Create(catalog.Rules), catalog.Find, SeoPolicy.StarterActor, now, Comment);
        var saved = policy.Versions.Single();
        events.Publish(SeoEvents.PolicyChanged, new PolicyChanged(saved.Number, SeoPolicy.StarterActor, now, []), SeoEvents.PolicySubject);
        await policies.AddAsync(policy, ct);
        return true;
    }
}
