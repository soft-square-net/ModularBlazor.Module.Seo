namespace soft.square.net.Seo.Linking;

/// <summary>
/// A concept the post carries, in the post's language: what the linker matches and where the link goes.
/// </summary>
/// <param name="Id">The concept's id (Keywords). Written on the link as <c>data-concept-id</c>, and matched against the
/// post's <c>keywordLinkExceptions</c>.</param>
/// <param name="Label">The concept's label in the post's language.</param>
/// <param name="AlternativeLabels">Its other labels in that language (also matched; the longest label wins).</param>
/// <param name="Slug">The concept's slug: its tag page is the tenant's tag prefix and this slug.</param>
/// <param name="SameAs">The concept's pages elsewhere (Wikidata, Wikipedia): the first http(s) one is the link
/// without tag pages.</param>
public sealed record KeywordLinkConcept(
    string Id,
    string? Label,
    IReadOnlyList<string>? AlternativeLabels = null,
    string? Slug = null,
    IReadOnlyList<string>? SameAs = null);

/// <summary>
/// The tenant's keyword link settings, from its SEO policy (the policy's <c>linking</c> section, carried with the
/// public post).
/// </summary>
/// <param name="Enabled">Off: no keyword links on any post.</param>
/// <param name="MaxLinks">Links per post. Keyword links and the post's own links share it, and the post's own links
/// count first (operations.md, "Link budget").</param>
/// <param name="Rel">The <c>rel</c> of a link to a concept's <c>sameAs</c> page (<c>nofollow</c>); null or empty for
/// none. Links to tag pages are the site's own and never get one.</param>
/// <param name="TagPrefix">The path of the tenant's tag pages (<c>/tag</c>): a concept with a slug links to
/// <c>/tag/{slug}</c>. Null while the tenant has no tag pages: concepts link to their first <c>sameAs</c>.</param>
public sealed record KeywordLinkSettings(bool Enabled = true, int MaxLinks = KeywordLinkSettings.StarterMaxLinks, string? Rel = null, string? TagPrefix = null)
{
    /// <summary>The starter policy's links per post.</summary>
    public const int StarterMaxLinks = 10;

    /// <summary>The starter policy's <c>rel</c> for links to <c>sameAs</c> pages.</summary>
    public const string StarterRel = "nofollow";

    /// <summary>The starter policy's settings: on, <see cref="StarterMaxLinks"/> links, <see cref="StarterRel"/>, no tag pages.</summary>
    public static KeywordLinkSettings Starter { get; } = new(true, StarterMaxLinks, StarterRel, null);
}

/// <summary>What the linker needs to link one post's body.</summary>
/// <param name="Culture">The post's language (<c>ar</c>, <c>en-GB</c>): the language of the labels and the body.</param>
/// <param name="Concepts">The post's concepts, with their labels in <paramref name="Culture"/>.</param>
/// <param name="Settings">The tenant's policy settings.</param>
/// <param name="PostKeywordLinks">The post's <c>keywordLinks</c> SEO value: false turns keyword links off for this post.</param>
/// <param name="Exceptions">The post's <c>keywordLinkExceptions</c>: ids of concepts not to link here.</param>
public sealed record KeywordLinkRequest(
    string Culture,
    IReadOnlyList<KeywordLinkConcept> Concepts,
    KeywordLinkSettings Settings,
    bool PostKeywordLinks = true,
    IReadOnlyCollection<string>? Exceptions = null);

/// <summary>A link the linker added.</summary>
/// <param name="ConceptId">The concept it links.</param>
/// <param name="Href">Where it points (a tag page path, or the concept's <c>sameAs</c> address).</param>
/// <param name="Text">The words it wraps, as they read (decoded).</param>
/// <param name="External">True for a <c>sameAs</c> link (with the policy's <c>rel</c>), false for a tag page.</param>
public sealed record KeywordLink(string ConceptId, string Href, string Text, bool External);

/// <summary>The linked body and the links that were added, in the order they appear.</summary>
public sealed record KeywordLinkResult(string Html, IReadOnlyList<KeywordLink> Links);
