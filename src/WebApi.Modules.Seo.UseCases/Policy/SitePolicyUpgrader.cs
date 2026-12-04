using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Modules.Seo.Core.PolicyAggregate.Specifications;
using soft.square.net.WebApi.Modules.Seo.UseCases.Rules;

namespace soft.square.net.WebApi.Modules.Seo.UseCases.Policy;

/// <summary>
/// Gives a tenant whose policy was saved before phase 3 the site settings (<see cref="SiteSettings.Starter"/>: AI
/// training blocked, thin tags under 3 posts, no <c>llms.txt</c>), AMP and the primary host
/// (<see cref="PublicationSettings.Starter"/>: no AMP, the Content setting's default) and, when it has no tag pages' path,
/// <see cref="LinkingSettings.StarterTagPrefix"/>, so keyword links point to Site's tag pages. Saved as the policy's next
/// version by <see cref="SeoPolicy.StarterActor"/> with <see cref="Comment"/>, and announced like any save. Runs when the
/// module is activated for a tenant, after <see cref="LinkingPolicyUpgrader"/>.
/// <para>It keeps everything else, and a tag prefix the tenant chose. It runs once per tenant: not when the current
/// version has site settings (an editor saved them), and not after it saved its version.</para>
/// </summary>
public sealed class SitePolicyUpgrader(IRepository<SeoPolicy> policies, IPolicyHistory history, IRuleCatalog catalog,
    IIntegrationEvents events, TimeProvider clock)
{
    public const string Comment = "The site settings";

    /// <summary>The version it saved, or null when there was nothing to do.</summary>
    public async Task<int?> UpgradeAsync(CancellationToken ct)
    {
        var policy = await policies.FirstOrDefaultAsync(new CurrentPolicySpec(), ct);
        if (policy is null) return null;
        var current = policy.Read();
        if (current.Site is not null) return null;
        if (await history.HasVersionAsync(SeoPolicy.StarterActor, Comment, ct)) return null;

        var linking = current.EffectiveLinking;
        var upgraded = current with
        {
            Site = SiteSettings.Starter,
            Publication = current.Publication ?? PublicationSettings.Starter,
            Linking = linking.TagPrefix is null ? linking with { TagPrefix = LinkingSettings.StarterTagPrefix } : linking
        };
        var now = clock.GetUtcNow();
        var saved = policy.Save(policy.Version, upgraded, catalog.Find, SeoPolicy.StarterActor, now, Comment);
        events.Publish(SeoEvents.PolicyChanged,
            new PolicyChanged(saved.Number, SeoPolicy.StarterActor, now, [.. current.Profiles.Keys.Order(StringComparer.Ordinal)]),
            SeoEvents.PolicySubject);
        await policies.UpdateAsync(policy, ct);
        return saved.Number;
    }
}
