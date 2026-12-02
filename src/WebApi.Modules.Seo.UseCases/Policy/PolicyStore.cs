using soft.square.net.WebApi.Modules.Seo.UseCases.Rules;
using soft.square.net.WebApi.Modules.Seo.Core.PolicyAggregate.Specifications;

namespace soft.square.net.WebApi.Modules.Seo.UseCases.Policy;

/// <summary>The policy's history, read without loading the aggregate (Infrastructure, a query on <c>policy_versions</c>).</summary>
public interface IPolicyHistory
{
    Task<PolicyVersionPage> ListAsync(int page, int pageSize, CancellationToken ct);

    /// <summary>One stored version, or null when the tenant has no such version.</summary>
    Task<PolicySnapshot?> GetAsync(int version, CancellationToken ct);
}

/// <summary>The tenant's current policy: the stored one, or the starter policy (version 0) when it never saved one.</summary>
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
