using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using soft.square.net.DynamicFields.Rendering;
using soft.square.net.DynamicFields.Rendering.Catalog;
using soft.square.net.DynamicFields.Rendering.Host;
using soft.square.net.DynamicFields.Rendering.Model;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modules.Seo.UseCases.Policy;
using soft.square.net.WebApi.Modules.Seo.UseCases.Rules;

namespace soft.square.net.WebApi.Modules.Seo.UseCases.Checks;

/// <summary>
/// Checks a post (design.md, "Checks"): reads it from Content as the caller (so only someone who may read it can check
/// it), <b>renders the page itself</b> with DynamicFields' displays (the <c>full</c> display, drafts included, the
/// library's starter display or layout when the tenant has none) in the language asked, then runs every rule the policy
/// turns on for the post's kind and language with that rule's limits, and answers the findings.
/// <para>
/// Answers are kept for a few minutes (<see cref="SeoOptions.CheckCacheMinutes"/>) per tenant, post, post version,
/// language and policy version, so the SEO panel and the publish step don't render the same version twice. Content
/// counts the version up on every change, so a kept answer is never one of an older text.
/// </para>
/// </summary>
public sealed class PostChecker(IPostSource posts, IRenderCatalogSource catalogs, IImageSource images, DisplayPageRenderer renderer,
    PolicyReader policies, IRuleCatalog ruleCatalog, IEnumerable<IPageRule> rules, IMemoryCache cache, ITenantContext tenant,
    IOptions<SeoOptions> options, TimeProvider clock, ILogger<PostChecker> log)
{
    /// <summary>The display checks render: the post page.</summary>
    public const string Display = "full";

    public const int MaxPostIdLength = 128;
    public const int MaxCultureLength = 35;

    private readonly IReadOnlyDictionary<string, IPageRule> _rules = rules.ToDictionary(r => r.Key, StringComparer.Ordinal);

    /// <summary>Checks one language of a post (null: its original language).</summary>
    public async Task<Result<CheckResultDto>> CheckAsync(string postId, int? version, string? culture, CancellationToken ct)
    {
        if (Invalid(postId, culture) is { } invalid) return invalid;
        var read = await ReadAsync(postId, ct);
        if (!read.IsSuccess) return read.Map(_ => default(CheckResultDto)!);
        return await CheckAsync(read.Value, version, culture, ct);
    }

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
            var result = await CheckAsync(read.Value, version, culture, ct);
            if (!result.IsSuccess) return result.Map(_ => (IReadOnlyList<CheckResultDto>)[]);
            results.Add(result.Value);
        }
        return results;
    }

    private static Result<CheckResultDto>? Invalid(string? postId, string? culture)
    {
        if (string.IsNullOrWhiteSpace(postId) || postId.Length > MaxPostIdLength || postId.Any(char.IsControl))
            return Result<CheckResultDto>.Invalid(new ValidationError(nameof(postId), "Name the post to check (its id)."));
        if (culture is not null && (culture.Trim().Length is 0 or > MaxCultureLength
                                    || !culture.Trim().All(ch => char.IsAsciiLetterOrDigit(ch) || ch == '-')))
            return Result<CheckResultDto>.Invalid(new ValidationError(nameof(culture), "The culture is a language tag such as ar, en or en-GB."));
        return null;
    }

    private async Task<Result<SourcePost>> ReadAsync(string postId, CancellationToken ct)
    {
        var (status, post) = await posts.GetAsync(postId.Trim(), ct);
        return status switch
        {
            PostReadStatus.Found when post is not null => post,
            PostReadStatus.Unavailable => Result<SourcePost>.Unavailable("Content could not be reached to read the post."),
            _ => Result<SourcePost>.NotFound($"Post {postId} was not found.")
        };
    }

    private async Task<Result<CheckResultDto>> CheckAsync(SourcePost post, int? version, string? culture, CancellationToken ct)
    {
        if (post.Document.SchemaId == SourceDocument.LegacySchemaId)
            return Result<CheckResultDto>.Invalid(new ValidationError("PostKind", "This post has no kind of DynamicFields to render it with; give it one first."));
        if (PostLanguage.Of(post, culture) is not { } language)
            return Result<CheckResultDto>.Invalid(new ValidationError(nameof(culture), $"The post has no {culture} translation: that language has no page to check."));

        var policy = await policies.CurrentAsync(ct);
        var arabic = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ar";
        var key = $"seo-check|{tenant.TenantId}|{post.Id}|{post.Version}|{language.Culture.ToLowerInvariant()}|{policy.Version}|{(arabic ? "ar" : "en")}";
        if (cache.TryGetValue(key, out CheckResultDto? kept) && kept is not null) return kept;

        var notes = new List<string>();
        if (version is { } asked && asked != post.Version)
            notes.Add($"Version {asked} was asked; the post is at version {post.Version} now, and that is what was checked.");

        RenderCatalog catalog;
        try { catalog = await new RenderCatalogLoader(catalogs).LoadAsync(language.Tree, Display, Device.Default, ct); }
        catch (Exception e) when (e is HttpRequestException or JsonException or InvalidOperationException
                                      || (e is TaskCanceledException && !ct.IsCancellationRequested))
        {
            log.LogWarning(e, "DynamicFields did not answer for the check of post {Post}", post.Id);
            return Result<CheckResultDto>.Unavailable("DynamicFields could not be reached to render the post.");
        }
        if (catalog.Field(language.Tree.Field, language.Tree.FieldVersion) is not { } rootField)
            return Result<CheckResultDto>.Unavailable($"DynamicFields gave no field {language.Tree.Field} version {language.Tree.FieldVersion} to render the post with.");

        var found = await images.ImagesAsync([.. FileIds(language.Tree, catalog)], ct);
        var sources = new RenderSources { Images = found, AssetOrigin = images.AssetOrigin };
        var profile = policy.Policy.Profiles.GetValueOrDefault(PolicyLanguage(language.Culture))
                      ?? policy.Policy.Profiles.GetValueOrDefault(PolicyLanguage(language.OriginalLanguage));
        var page = new PageInfo
        {
            OriginalLanguage = language.OriginalLanguage,
            SiteName = profile?.Name,
            XSite = profile?.XHandle,
            Publisher = profile?.Name is { Length: > 0 } name ? new RenderPublisher(name, profile.PrimaryHost is { } host ? "https://" + host : null) : null,
            Now = clock.GetUtcNow()
        };
        var rendered = await renderer.RenderAsync(new DisplayRenderRequest(language.Tree, catalog, Display, Device.Default, language.Culture,
            RenderMode.Page, sources, page, Preview: true));
        var context = new CheckContext(language, rootField, catalog, sources, rendered,
            PageFacts.Read(rendered.Html, CheckContext.BodyTextOf(language.Tree, catalog)), arabic);

        var findings = new List<(int Order, CheckFindingDto Finding)>();
        var notChecked = new List<string>();
        var resolved = PolicyResolver.Resolve(policy.Policy, ruleCatalog.Rules, post.PostKind, PolicyLanguage(language.Culture));
        for (var order = 0; order < resolved.Count; order++)
        {
            var rule = resolved[order];
            if (!rule.Available || rule.Level == SeoLevel.Off) continue;
            if (!_rules.TryGetValue(rule.Rule, out var check))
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
            ordered.All(f => f.Level != SeoLevel.Blocks), ordered, notChecked, [.. notes, .. context.Notes], clock.GetUtcNow());
        var minutes = options.Value.CheckCacheMinutes;
        if (minutes > 0) cache.Set(key, result, new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(minutes), Size = 1 });
        return result;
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
