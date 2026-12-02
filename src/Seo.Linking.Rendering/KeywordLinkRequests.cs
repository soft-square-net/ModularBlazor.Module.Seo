using System.Text.Json;
using System.Text.Json.Serialization;

namespace soft.square.net.Seo.Linking.Rendering;

/// <summary>
/// A concept as Content's public post carries it (<c>GET /api/content/public/{publicId}</c>, <c>concepts</c>): its id as
/// the post's values hold it, slug, names per language, <c>sameAs</c> links, and where the post names it (<c>from</c>:
/// the schema.org property, <c>keywords</c>, <c>about</c>, <c>mentions</c>, or the value's key).
/// </summary>
public sealed record PostConcept(
    string Id,
    string? Slug,
    IReadOnlyList<PostConceptNames>? Labels,
    IReadOnlyList<string>? SameAs,
    IReadOnlyList<string>? From = null);

/// <summary>A concept's names in one language: the one shown and its alternatives.</summary>
public sealed record PostConceptNames(string Language, string Name, IReadOnlyList<string>? Alternates = null);

/// <summary>
/// The tenant's keyword-link settings as Content's public post carries them (<c>linking</c>, read from Module.Seo's policy):
/// on or off, links per post (0: none), the <c>rel</c> of <c>sameAs</c> links, the tag pages' prefix (null: none), the
/// kinds of concepts linked (empty: all) and the policy version.
/// </summary>
public sealed record PostLinking(bool Enabled, int MaxLinks, string? Rel, string? TagPrefix, IReadOnlyList<string>? Concepts = null,
    int? PolicyVersion = null);

/// <summary>
/// Builds the <see cref="KeywordLinkRequest"/> of one post render from what the host has: the post's concepts, the policy's
/// settings and the post's own values (<c>keywordLinks</c>, <c>keywordLinkExceptions</c>), in the page's language.
/// </summary>
public static class KeywordLinkRequests
{
    /// <summary>The post's switch (a Boolean SEO value; on unless set to false).</summary>
    public const string KeywordLinksKey = "keywordLinks";

    /// <summary>The concepts (ids) never linked in the post.</summary>
    public const string ExceptionsKey = "keywordLinkExceptions";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };

    /// <summary>
    /// The request for a page in <paramref name="culture"/>; null when there is nothing to link with (no settings: Module.Seo
    /// not installed or not answering, so no links rather than links the tenant did not choose).
    /// <list type="bullet">
    /// <item>Each concept takes its names in the page's language (<c>ar-EG</c> falls back to <c>ar</c>); a concept without
    /// names in that language is left out: an English name is never matched in an Arabic body.</item>
    /// <item>When the policy names the kinds of concepts to link (<see cref="PostLinking.Concepts"/>), only the concepts
    /// the post names that way are linked.</item>
    /// <item><paramref name="postValues"/> is the post's root values (its <c>content</c>): <c>keywordLinks</c> false
    /// turns links off for the post, <c>keywordLinkExceptions</c> lists the concepts not to link.</item>
    /// </list>
    /// </summary>
    public static KeywordLinkRequest? For(string culture, IReadOnlyList<PostConcept>? concepts, PostLinking? linking, JsonElement postValues = default)
    {
        if (linking is null || string.IsNullOrWhiteSpace(culture)) return null;
        var kinds = new HashSet<string>((linking.Concepts ?? []).Where(k => !string.IsNullOrWhiteSpace(k)), StringComparer.OrdinalIgnoreCase);
        var picked = new List<KeywordLinkConcept>();
        foreach (var concept in concepts ?? [])
        {
            if (concept is null || string.IsNullOrWhiteSpace(concept.Id)) continue;
            if (kinds.Count > 0 && !(concept.From ?? []).Any(kinds.Contains)) continue;
            if (NamesIn(concept, culture) is not { } names) continue;
            picked.Add(new KeywordLinkConcept(concept.Id, names.Name, names.Alternates ?? [], concept.Slug, concept.SameAs ?? []));
        }
        return new KeywordLinkRequest(
            culture,
            picked,
            new KeywordLinkSettings(linking.Enabled, Math.Max(0, linking.MaxLinks), linking.Rel, linking.TagPrefix),
            PostSwitch(postValues),
            Exceptions(postValues));
    }

    /// <summary>
    /// The request from Content's public post as JSON (<c>GET /public/{publicId}</c>: its <c>concepts</c>,
    /// <c>linking</c> and <c>document.content</c>), for a page in <paramref name="culture"/>.
    /// </summary>
    public static KeywordLinkRequest? FromPublicPost(JsonElement post, string culture)
    {
        if (post.ValueKind != JsonValueKind.Object) return null;
        var linking = Property(post, "linking") is { ValueKind: JsonValueKind.Object } l ? l.Deserialize<PostLinking>(Json) : null;
        var concepts = Property(post, "concepts") is { ValueKind: JsonValueKind.Array } c ? c.Deserialize<List<PostConcept>>(Json) : null;
        var values = Property(post, "document") is { ValueKind: JsonValueKind.Object } d && Property(d, "content") is { } content ? content : default;
        return For(culture, concepts, linking, values);
    }

    /// <summary>The names of a concept in a language: an exact match, else the same primary language (<c>ar</c> for <c>ar-EG</c>).</summary>
    public static PostConceptNames? NamesIn(PostConcept concept, string culture)
    {
        var labels = (concept.Labels ?? []).Where(l => l is not null && !string.IsNullOrWhiteSpace(l.Language) && !string.IsNullOrWhiteSpace(l.Name)).ToList();
        var exact = labels.FirstOrDefault(l => string.Equals(l.Language.Trim(), culture.Trim(), StringComparison.OrdinalIgnoreCase));
        if (exact is not null) return exact;
        var primary = Primary(culture);
        return labels.FirstOrDefault(l => Primary(l.Language) == primary);
    }

    /// <summary>The post's <c>keywordLinks</c>: false only when the value says so.</summary>
    public static bool PostSwitch(JsonElement values) =>
        !(Property(values, KeywordLinksKey) is { } value
          && (value.ValueKind == JsonValueKind.False
              || (value.ValueKind == JsonValueKind.String && string.Equals(value.GetString(), "false", StringComparison.OrdinalIgnoreCase))));

    /// <summary>The post's <c>keywordLinkExceptions</c> (a list of ids, or one).</summary>
    public static IReadOnlyCollection<string> Exceptions(JsonElement values) => Strings(Property(values, ExceptionsKey));

    /// <summary>The strings of a value that is a list of strings (or numbers), or one string.</summary>
    public static IReadOnlyList<string> Strings(JsonElement? value)
    {
        if (value is not { } v) return [];
        IEnumerable<JsonElement> items = v.ValueKind == JsonValueKind.Array ? v.EnumerateArray() : [v];
        return [.. items.Select(i => i.ValueKind switch
            {
                JsonValueKind.String => i.GetString(),
                JsonValueKind.Number => i.GetRawText(),
                _ => null
            })
            .Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s!.Trim()).Distinct(StringComparer.Ordinal)];
    }

    internal static JsonElement? Property(JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Object) return null;
        if (element.TryGetProperty(name, out var exact)) return exact;
        foreach (var p in element.EnumerateObject())
            if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) return p.Value;
        return null;
    }

    private static string Primary(string culture) => culture.Split('-', '_')[0].Trim().ToLowerInvariant();
}
