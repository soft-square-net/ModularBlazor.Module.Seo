namespace soft.square.net.WebApi.Modules.Seo.Core.PolicyAggregate.Specifications;

/// <summary>The tenant's policy (the tenant filter is the DbContext's), without its history.</summary>
public sealed class CurrentPolicySpec : SingleResultSpecification<SeoPolicy>
{
    public CurrentPolicySpec() => Query.Take(1);
}
