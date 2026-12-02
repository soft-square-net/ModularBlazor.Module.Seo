using System.Globalization;
using Microsoft.Extensions.Caching.Memory;
using soft.square.net.Seo.Linking.Rendering;
using soft.square.net.WebApi.Contracts.Keywords;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modules.Seo.UseCases.Checks;
using soft.square.net.WebApi.Modules.Seo.UseCases.Links;

namespace soft.square.net.WebApi.Modules.Seo.UseCases.Suggestions;

/// <summary>
/// The post text the cheap sources read, once per post version, language and caller: <see cref="PostChecker.ReadTextAsync"/>
/// (as the caller, so only someone who may read the post gets suggestions for it), kept two minutes. The suggestion
/// service reads it first and keeps it; the sources, which the platform may ask in scopes of their own, find it kept.
/// </summary>
public sealed class SuggestionInputs(PostChecker checker, IMemoryCache cache, ITenantContext tenant, IAccessScopes access)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(2);

    public async Task<PostText> TextAsync(KeywordSuggestionRequest request, CancellationToken ct)
    {
        if (cache.TryGetValue(Key(request.PostId, request.Version, request.Culture), out PostText? kept) && kept is not null) return kept;
        var read = await checker.ReadTextAsync(request.PostId, request.Culture, ct);
        if (!read.IsSuccess)
            throw read.Status == ResultStatus.NotFound
                ? new UnauthorizedAccessException($"Post {request.PostId} was not found, or the caller may not read it.")
                : new InvalidOperationException($"Post {request.PostId} could not be read: {string.Join("; ", read.Errors.Concat(read.ValidationErrors.Select(e => e.ErrorMessage)))}");
        Keep(read.Value);
        return read.Value;
    }

    public void Keep(PostText text) =>
        cache.Set(Key(text.PostId, text.Version, text.Culture), text, new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = Lifetime, Size = 1 });

    private string Key(string postId, int version, string culture) =>
        $"seo-suggest-text|{tenant.TenantId}|{access.UserId}|{postId.Trim()}|{version}|{culture.Trim().ToLowerInvariant()}";
}

/// <summary>The reasons' words, in the caller's language (English or Arabic), like the checks' messages.</summary>
public static class SuggestionWords
{
    public static bool Arabic => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ar";

    public static string Language => Arabic ? "ar" : "en";

    public static string Say(string english, string arabic, params object[] args) =>
        string.Format(CultureInfo.InvariantCulture, Arabic ? arabic : english, args);
}

/// <summary>
/// <c>seo.text</c>, the text match (design.md, "Sources"): the tenant's concepts whose labels the post's text names, with
/// the keyword linker's matching, weighted by place and count (<see cref="ConceptMatch.Score"/>). A concept named only
/// once in the body is too weak to suggest (below <see cref="MinScore"/>).
/// </summary>
public sealed class TextMatchSuggester(SuggestionInputs inputs, IConceptDirectory directory) : IKeywordSuggester
{
    public const string ProviderKey = "seo.text";
    public const double MinScore = 0.15;

    public string Key => ProviderKey;
    public bool OnRequestOnly => false;

    public async Task<IReadOnlyList<KeywordSuggestion>> SuggestAsync(KeywordSuggestionRequest request, CancellationToken ct)
    {
        var text = await inputs.TextAsync(request, ct);
        var concepts = await directory.ConceptsAsync(ct)
                       ?? throw new InvalidOperationException("Keywords did not answer: the tenant's concepts could not be read.");
        var left = Left(request, text);
        return [.. ConceptMatcher.Find(text, concepts)
            .Where(m => m.Score >= MinScore && !left.Contains(m.Concept.Id))
            .Take(request.Take)
            .Select(m => new KeywordSuggestion(Math.Round(m.Score, 3))
            {
                ConceptId = m.Concept.Id,
                Name = m.Concept.Name,
                Type = m.Concept.Type,
                Fits = [m.Fits],
                Reasons = Reasons(m)
            })];
    }

    public static IReadOnlyList<string> Reasons(ConceptMatch m)
    {
        var reasons = new List<string>();
        if (m.Headline) reasons.Add(SuggestionWords.Say("In the headline", "في العنوان"));
        if (m.Description) reasons.Add(SuggestionWords.Say("In the description", "في الوصف"));
        if (m.FirstParagraph) reasons.Add(SuggestionWords.Say("In the first paragraph", "في الفقرة الأولى"));
        if (m.Body > 1 || (m.Body == 1 && !m.FirstParagraph))
            reasons.Add(m.Body == 1 ? SuggestionWords.Say("Once in the body", "مرة واحدة في النص") : SuggestionWords.Say("{0} times in the body", "{0} مرات في النص", m.Body));
        return reasons;
    }

    /// <summary>What no source suggests: the concepts on the post (the request's and its values') and the dismissed ones.</summary>
    internal static HashSet<string> Left(KeywordSuggestionRequest request, PostText text) =>
        new(request.Chosen.Concat(request.Dismissed).Concat(text.Named.Keys), StringComparer.Ordinal);
}

/// <summary>
/// Names and types of concepts the index names by id: the tenant's concept list when it has them, else Keywords one by
/// one (<see cref="IConceptSource"/>); a concept neither knows (retired, gone) is left out.
/// </summary>
public sealed class ConceptNames(IConceptDirectory directory, IConceptSource concepts)
{
    public async Task<IReadOnlyDictionary<string, DirectoryConcept>> OfAsync(IReadOnlyCollection<string> ids, string culture, CancellationToken ct)
    {
        var found = new Dictionary<string, DirectoryConcept>(StringComparer.Ordinal);
        if (ids.Count == 0) return found;
        if (await directory.ConceptsAsync(ct) is { } all)
            foreach (var c in all.Where(c => ids.Contains(c.Id))) found[c.Id] = c;
        var missing = ids.Where(id => !found.ContainsKey(id)).ToList();
        if (missing.Count > 0 && await concepts.ConceptsAsync(missing, ct) is { } more)
        {
            var primary = culture.Split('-')[0];
            foreach (var c in more)
            {
                var names = c.Labels ?? [];
                var name = names.FirstOrDefault(l => string.Equals(l.Language, culture, StringComparison.OrdinalIgnoreCase))
                           ?? names.FirstOrDefault(l => string.Equals(l.Language.Split('-')[0], primary, StringComparison.OrdinalIgnoreCase))
                           ?? names.FirstOrDefault();
                if (name is null) continue;
                found[c.Id] = new DirectoryConcept(c.Id, name.Name, null, [.. names.Select(n => n.Name)]);
            }
        }
        return found;
    }
}

/// <summary>
/// <c>seo.together</c>, used together (design.md, "Sources"): concepts that often appear with the ones the post already
/// carries, from the tenant's published posts (the index keeps each post's concepts). Among the newest
/// <see cref="MaxPosts"/> posts naming one of the post's concepts, a concept found in at least <see cref="MinPosts"/>
/// of them is suggested, scored by the share of those posts that name it (at most 0.75), with the concept it goes with
/// most as the reason.
/// </summary>
public sealed class UsedTogetherSuggester(SuggestionInputs inputs, ILinkGraphStore store, ConceptNames names) : IKeywordSuggester
{
    public const string ProviderKey = "seo.together";
    public const int MaxPosts = 300;
    public const int MinPosts = 2;
    public const double MaxScore = 0.75;

    public string Key => ProviderKey;
    public bool OnRequestOnly => false;

    public async Task<IReadOnlyList<KeywordSuggestion>> SuggestAsync(KeywordSuggestionRequest request, CancellationToken ct)
    {
        var text = await inputs.TextAsync(request, ct);
        var chosen = request.Chosen.Concat(text.Named.Keys).Distinct(StringComparer.Ordinal).ToList();
        if (chosen.Count == 0) return [];
        var self = int.TryParse(text.PostId, NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : 0;
        var posts = (await store.PostsNamingAsync(chosen, MaxPosts, ct)).Where(p => p != self).ToList();
        if (posts.Count < MinPosts) return [];
        var byPost = (await store.ConceptsAsync(posts, ct)).GroupBy(c => c.PostId)
            .Select(g => g.Select(c => c.ConceptId).ToHashSet(StringComparer.Ordinal)).ToList();
        var left = TextMatchSuggester.Left(request, text);
        var candidates = byPost.SelectMany(s => s).Where(c => !left.Contains(c)).GroupBy(c => c, StringComparer.Ordinal)
            .Select(g => (Concept: g.Key, Posts: g.Count())).Where(c => c.Posts >= MinPosts)
            .OrderByDescending(c => c.Posts).ThenBy(c => c.Concept, StringComparer.Ordinal).Take(request.Take * 2).ToList();
        if (candidates.Count == 0) return [];
        var known = await names.OfAsync([.. candidates.Select(c => c.Concept).Concat(chosen)], text.Culture, ct);
        var result = new List<KeywordSuggestion>();
        foreach (var (concept, count) in candidates)
        {
            if (!known.TryGetValue(concept, out var info)) continue;
            var partner = chosen.Select(c => (Concept: c, Both: byPost.Count(s => s.Contains(c) && s.Contains(concept))))
                .OrderByDescending(p => p.Both).ThenBy(p => p.Concept, StringComparer.Ordinal).First();
            var partnerName = known.TryGetValue(partner.Concept, out var p) ? p.Name : partner.Concept;
            result.Add(new KeywordSuggestion(Math.Round(Math.Min(MaxScore, MaxScore * count / posts.Count), 3))
            {
                ConceptId = concept,
                Name = info.Name,
                Type = info.Type,
                Fits = [ConceptTypes.IsEntity(info.Type) ? KeywordFits.Mentions : KeywordFits.Keywords],
                Reasons = [SuggestionWords.Say("Used with {0} in {1} posts", "استُخدم مع {0} في {1} منشورات", partnerName, partner.Both)]
            });
            if (result.Count == request.Take) break;
        }
        return result;
    }
}

/// <summary>
/// <c>seo.section</c> (design.md, "Sources"): concepts often used in the post's section (its primary category; for a
/// post Content does not say it of, the section it was published in). Among the newest <see cref="MaxPosts"/> published
/// posts of the section (at least <see cref="MinSectionPosts"/>), a concept named by at least <see cref="MinShare"/> of
/// them (and two) is suggested, scored by that share (at most 0.6).
/// </summary>
public sealed class SectionSuggester(SuggestionInputs inputs, ILinkGraphStore store, ConceptNames names) : IKeywordSuggester
{
    public const string ProviderKey = "seo.section";
    public const int MaxPosts = 200;
    public const int MinSectionPosts = 3;
    public const double MinShare = 0.15;
    public const double MaxScore = 0.6;

    public string Key => ProviderKey;
    public bool OnRequestOnly => false;

    public async Task<IReadOnlyList<KeywordSuggestion>> SuggestAsync(KeywordSuggestionRequest request, CancellationToken ct)
    {
        var text = await inputs.TextAsync(request, ct);
        var self = int.TryParse(text.PostId, NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : 0;
        var section = text.Section is { Length: > 0 } s ? s : (self > 0 ? (await store.PostAsync(self, ct))?.Section : null);
        if (section is null) return [];
        var posts = (await store.PostsInSectionAsync(section, MaxPosts, ct)).Where(p => p != self).ToList();
        if (posts.Count < MinSectionPosts) return [];
        var left = TextMatchSuggester.Left(request, text);
        var candidates = (await store.ConceptsAsync(posts, ct)).GroupBy(c => c.ConceptId, StringComparer.Ordinal)
            .Select(g => (Concept: g.Key, Posts: g.Select(c => c.PostId).Distinct().Count()))
            .Where(c => !left.Contains(c.Concept) && c.Posts >= 2 && c.Posts >= MinShare * posts.Count)
            .OrderByDescending(c => c.Posts).ThenBy(c => c.Concept, StringComparer.Ordinal).Take(request.Take * 2).ToList();
        if (candidates.Count == 0) return [];
        var known = await names.OfAsync([.. candidates.Select(c => c.Concept)], text.Culture, ct);
        return [.. candidates.Where(c => known.ContainsKey(c.Concept)).Take(request.Take).Select(c =>
        {
            var info = known[c.Concept];
            return new KeywordSuggestion(Math.Round(Math.Min(MaxScore, MaxScore * c.Posts / posts.Count), 3))
            {
                ConceptId = c.Concept,
                Name = info.Name,
                Type = info.Type,
                Fits = [ConceptTypes.IsEntity(info.Type) ? KeywordFits.Mentions : KeywordFits.Keywords],
                Reasons = [SuggestionWords.Say("Used in {0} of the last {1} posts in this section", "استُخدم في {0} من آخر {1} منشورًا في هذا القسم", c.Posts, posts.Count)]
            };
        })];
    }
}
