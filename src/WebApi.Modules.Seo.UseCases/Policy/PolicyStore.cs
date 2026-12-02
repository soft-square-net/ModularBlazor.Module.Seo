using soft.square.net.WebApi.Modules.Seo.UseCases.Rules;
using soft.square.net.WebApi.Modules.Seo.Core.PolicyAggregate.Specifications;

namespace soft.square.net.WebApi.Modules.Seo.UseCases.Policy;

/// <summary>The policy's history, read without loading the aggregate (Infrastructure, a query on <c>policy_versions</c>).</summary>
public interface IPolicyHistory
{
    Task<PolicyVersionPage> ListAsync(int page, int pageSize, CancellationToken ct);

    /// <summary>One stored version, or null when the tenant has no such version.</summary>
    Task<PolicySnapshot?> GetAsync(int version, CancellationToken ct);

    /// <summary>Whether a version was saved by <paramref name="savedBy"/> with exactly <paramref name="comment"/>.</summary>
    Task<bool> HasVersionAsync(string savedBy, string comment, CancellationToken ct);
}

/// <summary>
/// The tenant's current policy. Every tenant has a stored one (the module saves the starter policy as version 1 when it
/// is activated for the tenant); should that not have happened, the starter policy is read as version 0, unsaved.
/// </summary>
public sealed class PolicyReader(IReadRepository<SeoPolicy> policies, IRuleCatalog catalog)
{
    public async Task<PolicySnapshot> CurrentAsync(CancellationToken ct)
    {
        var policy = await policies.FirstOrDefaultAsync(new CurrentPolicySpec(), ct);
        return policy is null
            ? Starter(catalog)
            : new PolicySnapshot(policy.Version, false, policy.UpdatedBy, policy.UpdatedAt, null, policy.Read());
    }

    public static PolicySnapshot Starter(IRuleCatalog catalog) => new(0, true, null, null, null, StarterPolicy.Create(catalog.Rules));
}
