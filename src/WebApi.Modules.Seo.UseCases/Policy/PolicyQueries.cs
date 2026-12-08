using soft.square.net.WebApi.Modules.Seo.Core;
using soft.square.net.WebApi.Contracts.Tenancy;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Modules.Seo.UseCases.Rules;

namespace soft.square.net.WebApi.Modules.Seo.UseCases.Policy;

/// <summary>The tenant's current policy.</summary>
public sealed record GetPolicyQuery : IQuery<Result<PolicyDto>>;

public sealed class GetPolicyHandler(PolicyReader reader, IRuleCatalog catalog) : IQueryHandler<GetPolicyQuery, Result<PolicyDto>>
{
    public async ValueTask<Result<PolicyDto>> Handle(GetPolicyQuery query, CancellationToken ct) =>
        PolicyDto.From(await reader.CurrentAsync(ct), catalog);
}

/// <summary>The starter policy as it is today, to start again from it (the profile stays empty).</summary>
public sealed record GetStarterPolicyQuery : IQuery<Result<PolicyDto>>;

public sealed class GetStarterPolicyHandler(IRuleCatalog catalog) : IQueryHandler<GetStarterPolicyQuery, Result<PolicyDto>>
{
    public ValueTask<Result<PolicyDto>> Handle(GetStarterPolicyQuery query, CancellationToken ct) =>
        ValueTask.FromResult(Result<PolicyDto>.Success(PolicyDto.From(PolicyReader.Starter(catalog), catalog)));
}

/// <summary>A page of the policy's saved versions, newest first.</summary>
public sealed record ListPolicyVersionsQuery(int Page = 1, int PageSize = 20) : IQuery<Result<PolicyVersionPage>>;

public sealed class ListPolicyVersionsHandler(IPolicyHistory history, IOptions<SeoOptions> options)
    : IQueryHandler<ListPolicyVersionsQuery, Result<PolicyVersionPage>>
{
    public async ValueTask<Result<PolicyVersionPage>> Handle(ListPolicyVersionsQuery query, CancellationToken ct)
    {
        var max = options.Value.MaxPageSize;
        if (query.Page < 1 || query.PageSize < 1 || query.PageSize > max)
            return Result<PolicyVersionPage>.Invalid(new ValidationError(Texts.T("page starts at 1, pageSize is between 1 and {0}.", max)));
        return await history.ListAsync(query.Page, query.PageSize, ct);
    }
}

/// <summary>One saved version of the policy, as it was saved (version 1: the starter policy the module saved).</summary>
public sealed record GetPolicyVersionQuery(int Version) : IQuery<Result<PolicyDto>>;

public sealed class GetPolicyVersionHandler(IPolicyHistory history, IRuleCatalog catalog) : IQueryHandler<GetPolicyVersionQuery, Result<PolicyDto>>
{
    public async ValueTask<Result<PolicyDto>> Handle(GetPolicyVersionQuery query, CancellationToken ct)
    {
        var found = query.Version > 0 ? await history.GetAsync(query.Version, ct) : null;
        return found is null
            ? Result<PolicyDto>.NotFound(Texts.T("The policy has no version {0}.", query.Version))
            : PolicyDto.From(found, catalog);
    }
}

/// <summary>
/// The current policy's rules for a post kind and language, each with its level and limits there, and the
/// publication profile in that language: what a check of such a post uses (wave 3a), and the policy page's preview.
/// </summary>
public sealed record ResolvePolicyQuery(string? PostKind, string? Language) : IQuery<Result<ResolvedPolicyDto>>;

public sealed class ResolvePolicyHandler(PolicyReader reader, IRuleCatalog catalog, ITenantContext tenant) : IQueryHandler<ResolvePolicyQuery, Result<ResolvedPolicyDto>>
{
    public async ValueTask<Result<ResolvedPolicyDto>> Handle(ResolvePolicyQuery query, CancellationToken ct)
    {
        var kind = PolicyText.Key(query.PostKind);
        var language = PolicyText.Language(query.Language);
        if (kind is not null && !PolicyText.KeyPattern().IsMatch(kind))
            return Result<ResolvedPolicyDto>.Invalid(new ValidationError(Texts.T("'{0}' is not a post kind key (like 'post.news').", query.PostKind)));
        if (language is not null && !PolicyText.LanguagePattern().IsMatch(language))
            return Result<ResolvedPolicyDto>.Invalid(new ValidationError(Texts.T("'{0}' is not a language (like 'en' or 'ar').", query.Language)));

        var current = await reader.CurrentAsync(ct);
        var rules = PolicyResolver.Resolve(current.Policy, catalog.Rules, kind, language);
        var profile = language is null ? null : current.Policy.Profiles.GetValueOrDefault(language);
        return new ResolvedPolicyDto(current.Version, kind, language, rules, profile, current.Policy.EffectiveLinking,
            SiteHost(current.Policy, language, tenant.Tenant));
    }

    /// <summary>
    /// The site's host for a language: that language's own host, else the publication's primary host, else the first
    /// other profile (by language) with a host, else the tenant's first host name (the names the platform resolves the
    /// tenant by).
    /// </summary>
    public static string? SiteHost(PolicyDocument policy, string? language, TenantInfo? tenant)
    {
        if (language is not null && Host(policy.Profiles.GetValueOrDefault(language)?.PrimaryHost) is { } own) return own;
        if (Host(policy.EffectivePublication.PrimaryHost) is { } primary) return primary;
        foreach (var (_, profile) in policy.Profiles.OrderBy(p => p.Key, StringComparer.Ordinal))
            if (Host(profile.PrimaryHost) is { } other) return other;
        return tenant?.Hosts?.Select(Host).FirstOrDefault(h => h is not null);
    }

    internal static string? Host(string? host) => string.IsNullOrWhiteSpace(host) ? null : host.Trim().TrimEnd('/').ToLowerInvariant();
}
