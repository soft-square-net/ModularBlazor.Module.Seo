using System.Net;
using soft.square.net.WebApi.Modules.Seo.Core;
using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using soft.square.net.DynamicFields.Rendering;
using soft.square.net.DynamicFields.Rendering.Catalog;
using soft.square.net.DynamicFields.Rendering.Host;
using soft.square.net.DynamicFields.Rendering.Logic;
using soft.square.net.DynamicFields.Rendering.Model;
using soft.square.net.Seo.Linking.Rendering;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modules.Seo.UseCases.Policy;
using soft.square.net.WebApi.Modules.Seo.UseCases.Rules;
using soft.square.net.WebApi.Modules.Seo.UseCases.Suggestions;

namespace soft.square.net.WebApi.Modules.Seo.UseCases.Checks;

/// <summary>
/// Checks a post (design.md, "Checks"): reads it from Content as the caller (so only someone who may read it can check
/// it), <b>renders the page itself</b> with DynamicFields' displays (the <c>full</c> display, the library's starter
/// display or layout when the tenant has none) in the language asked, then runs every rule the policy turns on for the
/// post's kind and language with that rule's limits, and answers the findings.
/// <para>
/// The page is rendered as readers would get it: with the <b>keyword links</b> (<c>Seo.Linking</c> through DynamicFields'
/// body hook, from the post's concepts as Keywords names them and the policy's linking settings), so the rules read the
/// links readers get (the answer lists them in <c>keywordLinks</c>), and with <b><c>seo.related</c></b> filled from the module's index of published
/// posts. With <c>displays=draft</c> (the studio's check) it renders with the <b>display drafts</b>, so a design change
/// shows before it is published; publishing always checks the published displays, which is what readers get.
/// </para>
/// <para>
/// Answers with published displays are kept for a few minutes (<see cref="SeoOptions.CheckCacheMinutes"/>) per tenant,
/// post, post version, language and policy version, so the SEO panel and the publish step don't render the same version
/// twice. Content counts the version up on every change, so a kept answer is never one of an older text. Answers with
/// drafts are never kept: a display draft changes without the post's version.
/// </para>
/// <para>
/// Wave 7b: when the policy turns on <c>strong-match-missing</c>, the tenant's concepts (<see cref="IConceptDirectory"/>)
/// are matched in the page's text (<see cref="ConceptMatcher"/>, the keyword suggestions' text match) and the editor's
/// dismissals on the post are read, so the rule warns of a concept the text names strongly that the post leaves out. The
/// dismissals are part of the kept answer's key: a dismissal shows at the next check.
/// </para>
/// </summary>
public sealed class PostChecker(IPostSource posts, IRenderCatalogSource catalogs, IImageSource images, IConceptSource conceptSource,
    DisplayPageRenderer renderer, SeoRenderScope renderScope, PolicyReader policies, IRuleCatalog ruleCatalog, IEnumerable<IPageRule> rules,
    IMemoryCache cache, ITenantContext tenant, IOptions<SeoOptions> options, TimeProvider clock, ILogger<PostChecker> log,
    IConceptDirectory? directory = null, ISuggestionStore? suggestionStore = null, IRichResultSource? richResults = null,
    ISeoDefaultsSource? seoDefaults = null)
{
    /// <summary>The rules that read the head values a post kind's defaults can write (W9 P2).</summary>
    public static readonly IReadOnlySet<string> HeadRules =
        new HashSet<string>(StringComparer.Ordinal) { "title-width", "description-required", "description-length", "og-set", "x-set" };

    /// <summary>The rule that warns of a concept the text names strongly that the post leaves out.</summary>
    public const string StrongMatchRule = "strong-match-missing";

    /// <summary>The rule that warns of a property the kind's rich result requires; its data is DynamicFields'.</summary>
    public const string RichResultRule = "rich-result-complete";

    /// <summary>The display checks render: the post page.</summary>
    public const string Display = "full";

    public const int MaxPostIdLength = 128;
    public const int MaxCultureLength = 35;

    /// <summary>The displays a check renders with: <see cref="Published"/> (the default, and always for publishing) or <see cref="Draft"/>.</summary>
    public const string Published = "published";
    public const string Draft = "draft";

    /// <summary>The most concepts the check looks up for keyword links (Content's public post carries as many).</summary>
    public const int MaxConcepts = 50;

    private readonly IReadOnlyDictionary<string, IPageRule> _rules = rules.ToDictionary(r => r.Key, StringComparer.Ordinal);

    /// <summary>
    /// Checks one language of a post (null: its original language), with the published displays or, for
    /// <paramref name="displays"/> <c>draft</c>, the display drafts.
    /// </summary>
    public async Task<Result<CheckResultDto>> CheckAsync(string postId, int? version, string? culture, CancellationToken ct, string? displays = null)
    {
        if (Invalid(postId, culture) is { } invalid) return invalid;
        if (DisplaysOf(displays) is not { } which)
            return Result<CheckResultDto>.Invalid(new ValidationError(nameof(displays), Texts.T("displays is published (the default) or draft.")));
        var read = await ReadAsync(postId, ct);
        if (!read.IsSuccess) return read.Map(_ => default(CheckResultDto)!);
        return await CheckAsync(read.Value, version, culture, which == Draft, ct);
    }

    /// <summary>The displays asked for: <see cref="Published"/> when none, <see cref="Draft"/>, or null for anything else.</summary>
    public static string? DisplaysOf(string? displays) =>
        string.IsNullOrWhiteSpace(displays) ? Published
        : displays.Trim().ToLowerInvariant() switch { Published => Published, Draft or "drafts" => Draft, _ => null };

    /// <summary>Checks several languages of a post (empty: every language it has), reading it once.</summary>
    public async Task<Result<IReadOnlyList<CheckResultDto>>> CheckAllAsync(string postId, int? version, IReadOnlyList<string> cultures, CancellationToken ct)
    {
        foreach (var culture in cultures)
            if (Invalid(postId, culture) is { } invalid) return invalid.Map(_ => (IReadOnlyList<CheckResultDto>)[]);
        if (Invalid(postId, null) is { } bad) return bad.Map(_ => (IReadOnlyList<CheckResultDto>)[]);
        var read = await ReadAsync(postId, ct);
        if (!read.IsSuccess) return read.Map(_ => (IReadOnlyList<CheckResultDto>)[]);

        var results = new List<CheckResultDto>();
        foreach (var culture in cultures.Count == 0 ? PostLanguage.LanguagesOf(read.Value) : cultures)
        {
            var result = await CheckAsync(read.Value, version, culture, false, ct);
            if (!result.IsSuccess) return result.Map(_ => (IReadOnlyList<CheckResultDto>)[]);
            results.Add(result.Value);
        }
        return results;
    }

    private static Result<CheckResultDto>? Invalid(string? postId, string? culture)
    {
        if (string.IsNullOrWhiteSpace(postId) || postId.Length > MaxPostIdLength || postId.Any(char.IsControl))
            return Result<CheckResultDto>.Invalid(new ValidationError(nameof(postId), Texts.T("Name the post to check (its id).")));
        if (culture is not null && (culture.Trim().Length is 0 or > MaxCultureLength
                                    || !culture.Trim().All(ch => char.IsAsciiLetterOrDigit(ch) || ch == '-')))
            return Result<CheckResultDto>.Invalid(new ValidationError(nameof(culture), Texts.T("The culture is a language tag such as ar, en or en-GB.")));
        return null;
    }

    /// <summary>Reads a post as the caller (null culture checks nothing more): 404 when they may not read it.</summary>
    public async Task<Result<SourcePost>> ReadPostAsync(string postId, CancellationToken ct)
    {
        if (Invalid(postId, null) is { } invalid) return invalid.Map(_ => default(SourcePost)!);
        return await ReadAsync(postId, ct);
    }

    private async Task<Result<SourcePost>> ReadAsync(string postId, CancellationToken ct)
    {
        var (status, post) = await posts.GetAsync(postId.Trim(), ct);
        return status switch
        {
            PostReadStatus.Found when post is not null => post,
            PostReadStatus.Unavailable => Result<SourcePost>.Unavailable(SeoCheckProblems.ContentDown),
            _ => Result<SourcePost>.NotFound(Texts.T("Post {0} was not found.", postId))
        };
    }

    private async Task<Result<CheckResultDto>> CheckAsync(SourcePost post, int? version, string? culture, bool drafts, CancellationToken ct)
    {
        if (post.Document.SchemaId == SourceDocument.LegacySchemaId)
            return Result<CheckResultDto>.Invalid(new ValidationError("PostKind", Texts.T("This post has no kind of DynamicFields to render it with; give it one first.")));
        if (PostLanguage.Of(post, culture) is not { } language)
            return Result<CheckResultDto>.Invalid(new ValidationError(nameof(culture), Texts.T("The post has no {0} translation: that language has no page to check.", culture)));

        var policy = await policies.CurrentAsync(ct);
        var arabic = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ar";
        var resolved = PolicyResolver.Resolve(policy.Policy, ruleCatalog.Rules, post.PostKind, PolicyLanguage(language.Culture));
        var matching = directory is not null && resolved.Any(r => r.Rule == StrongMatchRule && r.Available && r.Level != SeoLevel.Off);
        IReadOnlyList<string> dismissed = matching && suggestionStore is not null
            ? [.. (await suggestionStore.DismissedAsync(post.Id, ct)).Select(d => d.Key).Order(StringComparer.Ordinal)]
            : [];
        var key = $"seo-check|{tenant.TenantId}|{post.Id}|{post.Version}|{language.Culture.ToLowerInvariant()}|{policy.Version}|{(arabic ? "ar" : "en")}|{string.Join(',', dismissed)}";
        if (!drafts && cache.TryGetValue(key, out CheckResultDto? kept) && kept is not null) return kept;

        var notes = new List<string>();
        if (version is { } asked && asked != post.Version)
            notes.Add($"Version {asked} was asked; the post is at version {post.Version} now, and that is what was checked.");

        var loaded = await CatalogAsync(post, language, drafts, ct);
        if (!loaded.IsSuccess) return loaded.Map(_ => default(CheckResultDto)!);
        var (catalog, rootField, draftsDenied) = loaded.Value;
        if (draftsDenied)
        {
            drafts = false;
            notes.Add("DynamicFields does not give the display drafts to this caller (dynamicfields.displays): the page was checked with the published displays.");
        }

        var profile = policy.Policy.Profiles.GetValueOrDefault(PolicyLanguage(language.Culture))
                      ?? policy.Policy.Profiles.GetValueOrDefault(PolicyLanguage(language.OriginalLanguage));
        // W9 P2: the head values with the kind's defaults, so the rules check what the page shows.
        ResolvedSeoCheck? head = null;
        var resolving = seoDefaults is not null && resolved.Any(r => HeadRules.Contains(r.Rule) && r.Available && r.Level != SeoLevel.Off);
        if (resolving) head = await seoDefaults!.ResolveAsync(language.Tree, language.Culture, profile?.Name, ct);

        var fileIds = FileIds(language.Tree, catalog).ToHashSet(StringComparer.Ordinal);
        if (head?.Image is { IsDefault: true, Value: { } kindImage }) fileIds.Add(kindImage); // the kind's fallback image is measured too
        var found = await images.ImagesAsync([.. fileIds], ct);
        var sources = new RenderSources { Images = found, AssetOrigin = images.AssetOrigin };
        var page = new PageInfo
        {
            OriginalLanguage = language.OriginalLanguage,
            SiteName = profile?.Name,
            XSite = profile?.XHandle,
            Publisher = profile?.Name is { Length: > 0 } name ? new RenderPublisher(name, profile.PrimaryHost is { } host ? "https://" + host : null) : null,
            Now = clock.GetUtcNow()
        };
        var named = await PrepareScopeAsync(post, language, catalog, policy.Policy, policy.Version, notes, ct);
        var rendered = await renderer.RenderAsync(new DisplayRenderRequest(language.Tree, catalog, Display, Device.Default, language.Culture,
            RenderMode.Page, sources, page, Preview: true));
        var context = new CheckContext(language, rootField, catalog, sources, rendered,
            PageFacts.Read(rendered.Html, CheckContext.BodyTextOf(language.Tree, catalog)), arabic)
        {
            Named = named,
            Dismissed = dismissed.ToHashSet(StringComparer.Ordinal),
            Resolved = head
        };
        if (resolving && head is null)
            context.Notes.Add("DynamicFields did not resolve the kind's search and sharing defaults: the post's own values were checked.");
        if (matching)
        {
            if (await directory!.ConceptsAsync(ct) is { } concepts) context.Matches = ConceptMatcher.Find(PostText.From(context, named), concepts);
            else context.Notes.Add("Keywords did not answer: the concepts the text names could not be looked up (strong-match-missing).");
        }

        if (richResults is not null && resolved.Any(r => r.Rule == RichResultRule && r.Available && r.Level != SeoLevel.Off))
        {
            // DynamicFields builds the JSON-LD for this from the values it is sent, so they go with their rules applied.
            context.RichResult = await richResults.CheckAsync(context.Tree, ct);
            if (context.RichResult is null) context.Notes.Add("DynamicFields did not say what the kind's rich result needs (rich-result-complete).");
        }

        var findings = new List<(int Order, CheckFindingDto Finding)>();
        var notChecked = new List<string>();
        for (var order = 0; order < resolved.Count; order++)
        {
            var rule = resolved[order];
            if (!rule.Available || rule.Level == SeoLevel.Off) continue;
            if (!_rules.TryGetValue(rule.Rule, out var check) || (rule.Rule == RichResultRule && context.RichResult is null))
            {
                notChecked.Add(rule.Rule);
                continue;
            }
            try
            {
                foreach (var f in check.Check(context, rule.Limits))
                    findings.Add((order, new CheckFindingDto(rule.Rule, rule.Level, f.Message, f.Fix,
                        new CheckWhereDto(f.Content, f.Property, language.Culture), f.Measure)));
            }
            catch (Exception e) when (e is KeyNotFoundException or InvalidOperationException or FormatException or ArgumentException)
            {
                // A limit the stored policy lacks, a value of an unexpected shape: the rule is skipped, never the whole check.
                log.LogWarning(e, "SEO rule {Rule} failed on post {Post}", rule.Rule, post.Id);
                notChecked.Add(rule.Rule);
                notes.Add($"{rule.Rule} could not be measured: {e.Message}");
            }
        }

        var ordered = findings.OrderByDescending(f => f.Finding.Level == SeoLevel.Blocks).ThenBy(f => f.Order).Select(f => f.Finding).ToList();
        var result = new CheckResultDto(policy.Version, new CheckedPostDto(post.Id.ToString(CultureInfo.InvariantCulture), post.Version, language.Culture, post.PostKind),
            ordered.All(f => f.Level != SeoLevel.Blocks), ordered, notChecked, [.. notes, .. context.Notes], clock.GetUtcNow())
        {
            Displays = drafts ? Draft : Published,
            KeywordLinks = [.. renderScope.LinksAdded.Select(l => new CheckKeywordLinkDto(l.ConceptId, l.Href, l.Text, l.External))]
        };
        var minutes = options.Value.CheckCacheMinutes;
        if (!drafts && !draftsDenied && minutes > 0) cache.Set(key, result, new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(minutes), Size = 1 });
        return result;
    }

    /// <summary>
    /// Fills the render's <see cref="SeoRenderScope"/>: the keyword links (the concepts the post's Keyword values name, as
    /// Keywords has them, with the policy's linking settings and the post's own switch and exceptions), the post's id and
    /// concepts for <c>seo.related</c>. When Keywords does not answer, the page is checked without keyword links and a note
    /// says so.
    /// </summary>
    private async Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> PrepareScopeAsync(SourcePost post, PostLanguage language, IRenderCatalog catalog, PolicyDocument policy, int policyVersion,
        List<string> notes, CancellationToken ct)
    {
        var named = NamedConcepts(language.Tree, catalog);
        var linking = policy.EffectiveLinking;
        IReadOnlyList<PostConcept>? found = [];
        if (named.Count > 0 && linking.Enabled && linking.MaxLinks > 0)
        {
            found = await conceptSource.ConceptsAsync([.. named.Keys], ct);
            if (found is null) notes.Add("Keywords did not answer: the page was checked without keyword links.");
        }
        renderScope.KeywordLinks = found is null ? null : KeywordLinkRequests.For(language.Culture,
            [.. found.Where(c => named.ContainsKey(c.Id)).Select(c => c with { From = named[c.Id] })],
            new PostLinking(linking.Enabled, linking.MaxLinks, linking.Rel, linking.TagPrefix, PolicyVersion: policyVersion),
            RenderLogic.Apply(language.Tree, catalog).Content);
        renderScope.PostId = post.Id.ToString(CultureInfo.InvariantCulture);
        renderScope.Concepts = [.. named.Keys];
        renderScope.Related = null;
        renderScope.LinksAdded = [];
        return named;
    }

    /// <summary>The fields and displays to render a post's language with, and its root field.</summary>
    private async Task<Result<(RenderCatalog Catalog, RenderField Root, bool DraftsDenied)>> CatalogAsync(SourcePost post, PostLanguage language, bool drafts, CancellationToken ct)
    {
        RenderCatalog catalog;
        var denied = false;
        try
        {
            try { catalog = await new RenderCatalogLoader(catalogs) { Drafts = drafts }.LoadAsync(language.Tree, Display, Device.Default, ct); }
            catch (HttpRequestException e) when (drafts && e.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized)
            {
                // DynamicFields gives display drafts only to callers with dynamicfields.displays (a writer has dynamicfields.read):
                // that is the caller's role, not a DynamicFields that is down. Check with what readers get instead.
                log.LogInformation(e, "DynamicFields does not give the display drafts to this caller; post {Post} is checked with the published displays", post.Id);
                denied = true;
                catalog = await new RenderCatalogLoader(catalogs).LoadAsync(language.Tree, Display, Device.Default, ct);
            }
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or InvalidOperationException
                                      || (e is TaskCanceledException && !ct.IsCancellationRequested))
        {
            log.LogWarning(e, "DynamicFields did not answer to render post {Post}", post.Id);
            return Result<(RenderCatalog, RenderField, bool)>.Unavailable(SeoCheckProblems.DynamicFieldsDown);
        }
        if (catalog.Field(language.Tree.Field, language.Tree.FieldVersion) is not { } rootField)
            return Result<(RenderCatalog, RenderField, bool)>.Unavailable(SeoCheckProblems.NoFieldDetail(language.Tree.Field, language.Tree.FieldVersion));
        return (catalog, rootField, denied);
    }

    /// <summary>
    /// The text of one language of a post (null: its original language) as the keyword suggestions read it: the page
    /// rendered with the published displays, without keyword links, related posts or images (none of them is text), read
    /// like the checks read it. The caller must be able to read the post (Content decides; 404 otherwise).
    /// </summary>
    public async Task<Result<PostText>> ReadTextAsync(string postId, string? culture, CancellationToken ct)
    {
        if (Invalid(postId, culture) is { } invalid) return invalid.Map(_ => default(PostText)!);
        var read = await ReadAsync(postId, ct);
        if (!read.IsSuccess) return read.Map(_ => default(PostText)!);
        var post = read.Value;
        if (post.Document.SchemaId == SourceDocument.LegacySchemaId)
            return Result<PostText>.Invalid(new ValidationError("PostKind", Texts.T("This post has no kind of DynamicFields to read it with; give it one first.")));
        if (PostLanguage.Of(post, culture) is not { } language)
            return Result<PostText>.Invalid(new ValidationError(nameof(culture), Texts.T("The post has no {0} translation.", culture)));

        var loaded = await CatalogAsync(post, language, false, ct);
        if (!loaded.IsSuccess) return loaded.Map(_ => default(PostText)!);
        var (catalog, rootField, _) = loaded.Value;
        renderScope.KeywordLinks = null;
        renderScope.PostId = post.Id.ToString(CultureInfo.InvariantCulture);
        renderScope.Concepts = [];
        renderScope.Related = [];
        renderScope.LinksAdded = [];
        var sources = new RenderSources { Images = new Dictionary<string, RenderImage>(), AssetOrigin = images.AssetOrigin };
        var rendered = await renderer.RenderAsync(new DisplayRenderRequest(language.Tree, catalog, Display, Device.Default, language.Culture,
            RenderMode.Page, sources, new PageInfo { OriginalLanguage = language.OriginalLanguage, Now = clock.GetUtcNow() }, Preview: true));
        var context = new CheckContext(language, rootField, catalog, sources, rendered,
            PageFacts.Read(rendered.Html, CheckContext.BodyTextOf(language.Tree, catalog)));
        return PostText.From(context, NamedConcepts(language.Tree, catalog));
    }

    /// <summary>
    /// The concepts the post's Keyword values name, root and nested contents, in document order (at most
    /// <see cref="MaxConcepts"/>), each with how it is named: the value's schema.org property (<c>keywords</c>,
    /// <c>about</c>, <c>mentions</c>), else its key, as Content's public post says it. A value its "show when" rule hides
    /// names none.
    /// </summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> NamedConcepts(RenderContent root, IRenderCatalog catalog)
    {
        var named = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        void Walk(RenderContent c, int depth)
        {
            if (depth > 12) return;
            if (catalog.Field(c.Field, c.FieldVersion) is { } field)
                foreach (var p in field.Properties.Where(p => p.Kind == PropertyKind.Keyword))
                {
                    var from = p.SchemaProperty is { Length: > 0 } schema ? schema : p.Key;
                    JsonElement? value = c.Content.ValueKind == JsonValueKind.Object && c.Content.TryGetProperty(p.Key, out var v) ? v : null;
                    foreach (var id in KeywordLinkRequests.Strings(value))
                    {
                        if (!named.TryGetValue(id, out var ways))
                        {
                            if (named.Count == MaxConcepts) continue;
                            named[id] = ways = [];
                        }
                        if (!ways.Contains(from)) ways.Add(from);
                    }
                }
            foreach (var child in c.Children ?? []) Walk(child, depth + 1);
        }
        Walk(RenderLogic.Apply(root, catalog), 1);
        return named.ToDictionary(kv => kv.Key, kv => (IReadOnlyList<string>)kv.Value, StringComparer.Ordinal);
    }

    /// <summary>The policy's language for a page's: the primary language (<c>ar</c> for <c>ar-EG</c>), lower case.</summary>
    public static string PolicyLanguage(string culture) => culture.Split('-')[0].Trim().ToLowerInvariant();

    /// <summary>Every file a value of the tree names (Storage tells which are images).</summary>
    public static IEnumerable<string> FileIds(RenderContent root, IRenderCatalog catalog)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        void Walk(RenderContent c, int depth)
        {
            if (depth > 12) return;
            if (catalog.Field(c.Field, c.FieldVersion) is { } field)
                foreach (var p in field.Properties.Where(p => p.Kind == PropertyKind.Asset))
                {
                    if (c.Content.ValueKind != JsonValueKind.Object || !c.Content.TryGetProperty(p.Key, out var value)) continue;
                    foreach (var item in value.ValueKind == JsonValueKind.Array ? value.EnumerateArray() : Enumerable.Repeat(value, 1))
                        if (item.ValueKind == JsonValueKind.String && item.GetString() is { Length: > 0 } id) ids.Add(id);
                }
            foreach (var child in c.Children ?? []) Walk(child, depth + 1);
        }
        Walk(root, 1);
        return ids;
    }
}
