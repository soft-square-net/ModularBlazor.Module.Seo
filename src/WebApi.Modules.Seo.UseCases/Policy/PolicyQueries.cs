using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Modules.Seo.UseCases.Rules;

namespace soft.square.net.WebApi.Modules.Seo.UseCases.Policy;

/// <summary>The tenant's current policy (the starter policy, version 0, when it never saved one).</summary>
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
            return Result<PolicyVersionPage>.Invalid(new ValidationError($"page starts at 1, pageSize is between 1 and {max}."));
        return await history.ListAsync(query.Page, query.PageSize, ct);
    }
}

/// <summary>One saved version of the policy, as it was saved (version 0: the starter policy).</summary>
public sealed record GetPolicyVersionQuery(int Version) : IQuery<Result<PolicyDto>>;

public sealed class GetPolicyVersionHandler(IPolicyHistory history, IRuleCatalog catalog) : IQueryHandler<GetPolicyVersionQuery, Result<PolicyDto>>
{
    public async ValueTask<Result<PolicyDto>> Handle(GetPolicyVersionQuery query, CancellationToken ct)
    {
        if (query.Version == 0) return PolicyDto.From(PolicyReader.Starter(catalog), catalog);
        var found = query.Version > 0 ? await history.GetAsync(query.Version, ct) : null;
        return found is null
            ? Result<PolicyDto>.NotFound($"The policy has no version {query.Version}.")
            : PolicyDto.From(found, catalog);
    }
}

/// <summary>
/// The current policy's rules for a post kind and language, each with its level and limits there, and the
/// publication profile in that language: what a check of such a post uses (wave 3a), and the policy page's preview.
/// </summary>
public sealed record ResolvePolicyQuery(string? PostKind, string? Language) : IQuery<Result<ResolvedPolicyDto>>;

public sealed class ResolvePolicyHandler(PolicyReader reader, IRuleCatalog catalog) : IQueryHandler<ResolvePolicyQuery, Result<ResolvedPolicyDto>>
{
    public async ValueTask<Result<ResolvedPolicyDto>> Handle(ResolvePolicyQuery query, CancellationToken ct)
    {
        var kind = PolicyText.Key(query.PostKind);
        var language = PolicyText.Language(query.Language);
        if (kind is not null && !PolicyText.KeyPattern().IsMatch(kind))
            return Result<ResolvedPolicyDto>.Invalid(new ValidationError($"'{query.PostKind}' is not a post kind key (like 'post.news')."));
        if (language is not null && !PolicyText.LanguagePattern().IsMatch(language))
            return Result<ResolvedPolicyDto>.Invalid(new ValidationError($"'{query.Language}' is not a language (like 'en' or 'ar')."));

        var current = await reader.CurrentAsync(ct);
        var rules = PolicyResolver.Resolve(current.Policy, catalog.Rules, kind, language);
        var profile = language is null ? null : current.Policy.Profiles.GetValueOrDefault(language);
        return new ResolvedPolicyDto(current.Version, kind, language, rules, profile);
    }
}
