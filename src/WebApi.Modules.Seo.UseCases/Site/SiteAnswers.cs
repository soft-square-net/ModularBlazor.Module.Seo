using soft.square.net.WebApi.Modules.Seo.Core;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modules.Seo.Core.Site;
using soft.square.net.WebApi.Modules.Seo.UseCases.Links;
using soft.square.net.WebApi.Modules.Seo.UseCases.Policy;

namespace soft.square.net.WebApi.Modules.Seo.UseCases.Site;

/// <summary>
/// What Site needs of the policy for every request (<c>GET /api/seo/site/settings.json</c>), kept in its cache.
/// </summary>
/// <param name="Version">The policy version it comes from: when it changes, Site reads the redirects and head values again.</param>
/// <param name="Indexable">Whether this environment may be indexed. Off: every page <c>noindex</c>, a "staging" ribbon.</param>
/// <param name="Amp">Whether posts have AMP pages. Off: <c>/amp/…</c> answers 301 to the post's page, no <c>amphtml</c>.</param>
/// <param name="PrimaryHost">The host canonical addresses use: the publication's, else another language's, else the
/// tenant's first host name; other site hosts answer 301 to it. Null when none is known.</param>
/// <param name="Hosts">The host of each language of the profile: its own, else <paramref name="PrimaryHost"/>.</param>
/// <param name="Languages">The languages the publication profile has, in order.</param>
/// <param name="TagPrefix">The tag pages' path (<c>/tags</c>: <c>/{language}/tags/{slug}</c>); null: no tag pages.</param>
/// <param name="ThinTagThreshold">A tag with fewer posts is <c>noindex</c> and out of the sitemaps; 0: never thin.</param>
/// <param name="LlmsTxt">Whether <c>/llms.txt</c> is served (forward it only then).</param>
public sealed record SiteSettingsDto(
    int Version,
    bool Indexable,
    bool Amp,
    string? PrimaryHost,
    IReadOnlyDictionary<string, string> Hosts,
    IReadOnlyList<string> Languages,
    string? TagPrefix,
    int ThinTagThreshold,
    bool LlmsTxt);

/// <summary>A redirect as Site applies it.</summary>
/// <param name="From">The old address: a path, decoded (<c>/أخبار</c>), no trailing <c>/</c>; with a query (<c>/article.php?id=5</c>)
/// it matches only that query, else any.</param>
/// <param name="To">A path on the site or an http(s) address; null for 410.</param>
/// <param name="Status">301, 302 or 410.</param>
public sealed record SiteRedirect(string From, string? To, int Status);

/// <summary>Every manual redirect of the site (<c>GET /api/seo/site/redirects.json</c>), by old address.</summary>
public sealed record SiteRedirectsDto(IReadOnlyList<SiteRedirect> Items);

/// <summary>A site page's head values (<c>GET /api/seo/site/head.json</c>), and the page they are for.</summary>
public sealed record SiteHeadDto(string Page, string Language, int PageNumber, string Title, string? Description, bool Noindex, string? NoindexReason);

/// <summary>An image of the publication profile as Site writes it in JSON-LD: its address and, when known, its size.</summary>
public sealed record SiteProfileImage(string Url, int? Width, int? Height);

/// <summary>
/// The publication in one language (<c>GET /api/seo/site/profile.json</c>), for the <c>publisher</c> of Site's JSON-LD:
/// its name, other name, logo and its own profiles elsewhere. Every part is optional; a profile with nothing set answers
/// with the language only.
/// </summary>
public sealed record SiteProfileDto(string Language, string? Name, string? AlternateName, SiteProfileImage? Logo, IReadOnlyList<string>? SameAs);

/// <summary><c>GET /site/profile.json?language=</c>.</summary>
public sealed record GetSiteProfileQuery(string? Language) : IQuery<Result<SiteProfileDto>>;

/// <summary><c>GET /site/settings.json</c>.</summary>
public sealed record GetSiteSettingsQuery : IQuery<Result<SiteSettingsDto>>;

/// <summary><c>GET /site/redirects.json</c>.</summary>
public sealed record GetSiteRedirectsQuery : IQuery<Result<SiteRedirectsDto>>;

/// <summary>
/// <c>GET /site/head.json?page=home|section|tag&amp;language=&amp;name=&amp;description=&amp;concept=&amp;pageNumber=</c>:
/// the head of a site page. Site passes the section's or tag's name and description in the language (from Content's
/// lists) and, for a tag, the concept's id (for thin tags).
/// </summary>
public sealed record GetSiteHeadQuery(string? Page, string? Language, string? Name, string? Description, string? Concept, int PageNumber = 1)
    : IQuery<Result<SiteHeadDto>>;

public sealed class SiteAnswerHandlers(PolicyReader reader, SiteIndexing indexing, ITenantContext tenant, IReadRepository<Redirect> redirects,
    ILinkGraphStore graph, IOptions<SeoOptions> options) :
    IQueryHandler<GetSiteSettingsQuery, Result<SiteSettingsDto>>,
    IQueryHandler<GetSiteRedirectsQuery, Result<SiteRedirectsDto>>,
    IQueryHandler<GetSiteHeadQuery, Result<SiteHeadDto>>,
    IQueryHandler<GetSiteProfileQuery, Result<SiteProfileDto>>
{
    public async ValueTask<Result<SiteProfileDto>> Handle(GetSiteProfileQuery query, CancellationToken ct)
    {
        var language = PolicyText.Language(query.Language);
        if (language is null || !PolicyText.LanguagePattern().IsMatch(language))
            return Result<SiteProfileDto>.Invalid(new ValidationError(Texts.T("language is the page's language (like 'en' or 'ar').")));
        var profile = Profile((await reader.CurrentAsync(ct)).Policy, language);
        SiteProfileImage? logo = profile?.Logo is { Url.Length: > 0 } image ? new(image.Url, image.Width, image.Height) : null;
        return new SiteProfileDto(language, PolicyText.Text(profile?.Name), PolicyText.Text(profile?.AlternateName), logo,
            profile?.SameAs is { Count: > 0 } sameAs ? [.. sameAs.Where(s => !string.IsNullOrWhiteSpace(s))] : null);
    }

    public async ValueTask<Result<SiteSettingsDto>> Handle(GetSiteSettingsQuery query, CancellationToken ct)
    {
        var current = await reader.CurrentAsync(ct);
        var policy = current.Policy;
        var primary = ResolvePolicyHandler.SiteHost(policy, null, tenant.Tenant);
        var languages = policy.Profiles.Keys.Order(StringComparer.Ordinal).ToList();
        var hosts = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var language in languages)
            if ((ResolvePolicyHandler.Host(policy.Profiles[language].PrimaryHost) ?? primary) is { } host)
                hosts[language] = host;
        var site = policy.EffectiveSite;
        return new SiteSettingsDto(current.Version, indexing.Indexable, policy.EffectivePublication.Amp, primary, hosts, languages,
            policy.EffectiveLinking.TagPrefix, site.ThinTagThreshold, site.LlmsTxt);
    }

    public async ValueTask<Result<SiteRedirectsDto>> Handle(GetSiteRedirectsQuery query, CancellationToken ct)
    {
        var all = await redirects.ListAsync(new RedirectsSpec(take: options.Value.MaxRedirects), ct);
        return new SiteRedirectsDto([.. all.Select(r => new SiteRedirect(r.From, r.To, r.Status))]);
    }

    public async ValueTask<Result<SiteHeadDto>> Handle(GetSiteHeadQuery query, CancellationToken ct)
    {
        var page = PolicyText.Key(query.Page);
        var language = PolicyText.Language(query.Language);
        if (page is null || !SitePageKinds.All.Contains(page))
            return Result<SiteHeadDto>.Invalid(new ValidationError(Texts.T("page is one of {0}.", string.Join(", ", SitePageKinds.All))));
        if (language is null || !PolicyText.LanguagePattern().IsMatch(language))
            return Result<SiteHeadDto>.Invalid(new ValidationError(Texts.T("language is the page's language (like 'en' or 'ar').")));
        if (query.PageNumber < 1) return Result<SiteHeadDto>.Invalid(new ValidationError(Texts.T("pageNumber starts at 1.")));
        if (page != SitePageKinds.Home && string.IsNullOrWhiteSpace(query.Name))
            return Result<SiteHeadDto>.Invalid(new ValidationError(Texts.T("A section or tag page needs its name in the language (name).")));
        if (query.Name is { Length: > 500 } || query.Description is { Length: > 2000 })
            return Result<SiteHeadDto>.Invalid(new ValidationError(Texts.T("name is at most 500 characters, description 2000.")));

        var current = await reader.CurrentAsync(ct);
        var policy = current.Policy;
        int? posts = page == SitePageKinds.Tag && PolicyText.Text(query.Concept) is { } concept
            ? await graph.PostsNamingCountAsync(concept, language, ct)
            : null;
        var head = SiteHead.Build(page, language, Profile(policy, language), ResolvePolicyHandler.SiteHost(policy, language, tenant.Tenant),
            query.Name, query.Description, query.PageNumber, posts, policy.EffectiveSite, indexing.Indexable);
        return new SiteHeadDto(page, language, query.PageNumber, head.Title, head.Description, head.Noindex, head.NoindexReason);
    }

    /// <summary>The profile in the language, else in its primary language (<c>ar</c> for <c>ar-eg</c>).</summary>
    private static PublicationProfile? Profile(PolicyDocument policy, string language) =>
        policy.Profiles.GetValueOrDefault(language) ?? policy.Profiles.GetValueOrDefault(language.Split('-')[0]);
}
