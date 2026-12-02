namespace soft.square.net.WebApi.Modules.Seo.Core.PolicyAggregate;

/// <summary>
/// The content of one version of a tenant's SEO policy, stored as JSON (<see cref="PolicyJson"/>). Phase 1 holds the
/// rules and the publication profile; later phases add their own sections (keyword links, robots, sitemaps, hosts,
/// IndexNow) next to them, so a reader ignores what it does not know.
/// </summary>
/// <param name="Rules">One entry per rule the policy sets, built-in or added by another module.</param>
/// <param name="Profiles">The publication profile per language (<c>en</c>, <c>ar</c>).</param>
public sealed record PolicyDocument(IReadOnlyList<RuleSetting> Rules, IReadOnlyDictionary<string, PublicationProfile> Profiles)
{
    public static PolicyDocument Empty { get; } = new([], new Dictionary<string, PublicationProfile>());
}

/// <summary>
/// A rule's place in the policy: its level and limits for every post, and overrides for a post kind, a language, or
/// both. The most specific override that sets a value wins (kind and language, then kind, then language, then the rule).
/// </summary>
/// <param name="Rule">The rule's key: <c>image-alt</c>, <c>body-min-words</c>, <c>ai.readability</c>.</param>
/// <param name="Level">Off, warning or blocks, for posts no override matches.</param>
/// <param name="Limits">The rule's limits by name (<c>maxChars</c>: 160); a limit left out takes the rule's default.</param>
/// <param name="Overrides">Different levels or limits for a post kind and/or a language.</param>
public sealed record RuleSetting(
    string Rule,
    SeoLevel Level,
    IReadOnlyDictionary<string, int>? Limits = null,
    IReadOnlyList<RuleOverride>? Overrides = null);

/// <summary>A rule's level or limits for posts of one kind, in one language, or both.</summary>
/// <param name="PostKind">A DynamicFields post kind key (<c>post.news</c>), or null for every kind.</param>
/// <param name="Language">A language (<c>ar</c>, <c>en</c>), or null for every language.</param>
/// <param name="Level">The level there, or null to keep the less specific one.</param>
/// <param name="Limits">The limits there; those left out keep the less specific value.</param>
public sealed record RuleOverride(
    string? PostKind = null,
    string? Language = null,
    SeoLevel? Level = null,
    IReadOnlyDictionary<string, int>? Limits = null);

/// <summary>
/// The publication as search engines and social networks see it, in one language: written on every page as the
/// <c>publisher</c> (<c>NewsMediaOrganization</c>), on the home page with <c>WebSite</c>, and as <c>twitter:site</c>
/// (see site-and-crawl.md, "The publication profile"). Every part is optional; a renderer leaves out what is not set.
/// </summary>
/// <param name="Name">The publication's name (also the site name Google shows).</param>
/// <param name="AlternateName">Another name it is known by (an acronym, the other script).</param>
/// <param name="Logo">The logo, at least 112 px (a Storage file with a public URL).</param>
/// <param name="AmpLogo">The 600×60 logo AMP pages ask for, when the tenant uses AMP.</param>
/// <param name="SameAs">The publication's own profiles elsewhere (social networks, Wikipedia, Wikidata).</param>
/// <param name="PrimaryHost">The host name canonical URLs, sitemaps and hreflang use in this language (<c>www.example.com</c>).</param>
/// <param name="TrustPages">Links to the trust pages, by schema.org property (<see cref="TrustPageKeys"/>).</param>
/// <param name="XHandle">The X account, with its <c>@</c> (<c>twitter:site</c>).</param>
/// <param name="GoogleNewsName">The publication name in the Google News sitemap, when it differs from <paramref name="Name"/>.</param>
public sealed record PublicationProfile(
    string? Name = null,
    string? AlternateName = null,
    ProfileImage? Logo = null,
    ProfileImage? AmpLogo = null,
    IReadOnlyList<string>? SameAs = null,
    string? PrimaryHost = null,
    IReadOnlyDictionary<string, string>? TrustPages = null,
    string? XHandle = null,
    string? GoogleNewsName = null);

/// <summary>An image of the profile: the Storage file's id, and the public URL it had when it was picked.</summary>
public sealed record ProfileImage(string? AssetId, string Url, int? Width = null, int? Height = null);

/// <summary>The trust pages a profile links to: the schema.org properties of <c>NewsMediaOrganization</c>.</summary>
public static class TrustPageKeys
{
    public const string PublishingPrinciples = "publishingPrinciples";
    public const string CorrectionsPolicy = "correctionsPolicy";
    public const string EthicsPolicy = "ethicsPolicy";
    public const string Masthead = "masthead";
    public const string OwnershipFundingInfo = "ownershipFundingInfo";
    public const string ActionableFeedbackPolicy = "actionableFeedbackPolicy";
    public const string VerificationFactCheckingPolicy = "verificationFactCheckingPolicy";
    public const string UnnamedSourcesPolicy = "unnamedSourcesPolicy";

    public static IReadOnlyList<string> All { get; } =
    [
        PublishingPrinciples, CorrectionsPolicy, EthicsPolicy, Masthead, OwnershipFundingInfo, ActionableFeedbackPolicy,
        VerificationFactCheckingPolicy, UnnamedSourcesPolicy
    ];
}
