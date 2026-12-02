using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Modules.Seo.Core.PolicyAggregate.Specifications;
using soft.square.net.WebApi.Modules.Seo.UseCases.Rules;

namespace soft.square.net.WebApi.Modules.Seo.UseCases.Policy;

/// <summary>
/// Gives a tenant whose policy was saved before phase 2 the keyword link settings (<see cref="LinkingSettings.Starter"/>),
/// saved as the policy's next version by <see cref="SeoPolicy.StarterActor"/> with <see cref="Comment"/>, and announced
/// like any save. Runs when the module is activated for a tenant, after <see cref="StarterPolicyUpgrader"/>.
/// <para>It keeps what the tenant has: the rules, the profile, and keyword link settings the current version already
/// has (an editor saved them), in which case there is nothing to do. It runs once per tenant: not after it saved its
/// version, and not when there is nothing to add.</para>
/// </summary>
public sealed class LinkingPolicyUpgrader(IRepository<SeoPolicy> policies, IPolicyHistory history, IRuleCatalog catalog,
    IIntegrationEvents events, TimeProvider clock)
{
    public const string Comment = "The keyword link settings";

    /// <summary>The version it saved, or null when there was nothing to do.</summary>
    public async Task<int?> UpgradeAsync(CancellationToken ct)
    {
        var policy = await policies.FirstOrDefaultAsync(new CurrentPolicySpec(), ct);
        if (policy is null) return null;
        var current = policy.Read();
        if (current.Linking is not null) return null;
        if (await history.HasVersionAsync(SeoPolicy.StarterActor, Comment, ct)) return null;

        var now = clock.GetUtcNow();
        var saved = policy.Save(policy.Version, current with { Linking = LinkingSettings.Starter }, catalog.Find, SeoPolicy.StarterActor, now, Comment);
        events.Publish(SeoEvents.PolicyChanged,
            new PolicyChanged(saved.Number, SeoPolicy.StarterActor, now, [.. current.Profiles.Keys.Order(StringComparer.Ordinal)]),
            SeoEvents.PolicySubject);
        await policies.UpdateAsync(policy, ct);
        return saved.Number;
    }
}
