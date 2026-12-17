using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.WebAssembly.Authentication;
using soft.square.net.ModularBlazor.Abstractions;
using soft.square.net.WebApi.Modules.Seo.Client;

namespace soft.square.net.Module.Seo.Panel;

/// <summary>
/// The SEO panel: a post's SEO values (SEO title, description, the Open Graph and X sets, canonical, <c>noindex</c>), the
/// results of the SEO check with "go to" links, Validate, and a search-result and social-card preview. Content's post page
/// and the ContentDesigner studio host it (docs/panel.md has the contract).
/// <para>
/// Checks run when the panel opens, after a save (the panel's own, or the host's: a new <see cref="Version"/> or
/// <see cref="CheckRequest"/>), and on Validate; never while the editor types. The previews and counters follow the
/// typing, measured as the rules measure; the previews read the values as the kind's value rules leave them
/// (<see cref="PreviewValues"/>).
/// </para>
/// </summary>
public partial class SeoPanel
{
    // ---- The contract (docs/panel.md). Only BCL types, so a host can mount it without referencing this module. ----

    /// <summary>The post's id in Content. Required.</summary>
    [Parameter, EditorRequired] public string? PostId { get; set; }

    /// <summary>
    /// The post version the host has open. When it changes (the host saved), the panel reads the post again and checks the
    /// new version. Null: the current version.
    /// </summary>
    [Parameter] public int? Version { get; set; }

    /// <summary>The language to show and check (<c>ar</c>, <c>en-GB</c>); null: the post's original language.</summary>
    [Parameter] public string? Culture { get; set; }

    /// <summary>
    /// "Go to" on a result whose place is outside the panel (the headline, the body, a block): the location as text,
    /// <c>property</c> or <c>{content node id}/{property}</c> (<see cref="SeoLocation.Parse"/>). Results about the panel's
    /// own values move focus within the panel and are not raised. Without a handler only those results have the link.
    /// </summary>
    [Parameter] public EventCallback<string> GoTo { get; set; }

    /// <summary>The panel saved the post's SEO values: the post's new version. The host should read the post again.</summary>
    [Parameter] public EventCallback<int> Saved { get; set; }

    /// <summary>
    /// The host has unsaved changes to the post: the panel does not save (Content would refuse the older version, or the
    /// host would then save over the panel's values) and asks to save the post first.
    /// </summary>
    [Parameter] public bool HostHasChanges { get; set; }

    /// <summary>Show the values without editing them (the checks and previews still work).</summary>
    [Parameter] public bool ReadOnly { get; set; }

    /// <summary>
    /// Any new value says the host saved without telling its version: the panel reads the post again (keeping values being
    /// typed) and checks it.
    /// </summary>
    [Parameter] public int CheckRequest { get; set; }

    /// <summary>
    /// The host reads the post again when <see cref="Saved"/> is raised. False (a page that does not listen): after a
    /// save the panel says the page shows an older version until it is reloaded.
    /// </summary>
    [Parameter] public bool HostReloadsOnSave { get; set; } = true;

    /// <summary>
    /// The displays the check renders with: <c>draft</c> in the studio, so a design change shows in the checks before it is
    /// published; null: the published displays, what readers get.
    /// </summary>
    [Parameter] public string? Displays { get; set; }

    /// <summary>Checks the post now (as Validate does). For hosts that hold a reference to the panel.</summary>
    public Task CheckAsync() => RunCheckAsync();

    /// <summary>Reads the post again (the host saved it) and checks it.</summary>
    public async Task ReloadAsync()
    {
        if (await LoadPostAsync()) await RunCheckAsync();
    }

    // ---- State ----

    private PanelPost? _post;
    private PostInLanguage? _view;
    private SeoForm _form = new();
    private PanelRules? _rules;
    private string? _rulesFrom;
    private PanelLimits _limits = PanelLimits.Starter;
    private PublicationProfile? _profile;
    private string? _siteHost;
    private CheckSummary? _check;
    private string? _checkError;
    private bool _checking;
    private bool _saving;
    private string? _notice;
    private string? _loadedFor;
    private int? _versionSeen;
    private string? _cultureSeen;
    private int _checkRequestSeen;
    private string? _limitsFor;
    private readonly Dictionary<string, ElementReference> _fields = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ImagePreview?> _images = new(StringComparer.Ordinal);
    private string _socialTab = "og";

    private sealed record ImagePreview(string? Url, int Width, int Height);

    private HttpClient ContentHttp => _contentHttp ??= HttpClients.CreateClient(HttpClientNames.WebApi);
    private HttpClient? _contentHttp;

    private string? PostIdTrimmed => string.IsNullOrWhiteSpace(PostId) ? null : PostId.Trim();

    /// <summary>The post may be edited here now, in this language.</summary>
    private bool CanSave => !ReadOnly && _post is not null && _view is not null
                            && (_view.IsOriginal ? _post.CanEditValues : _post.CanTranslate);

    private bool Dir_Rtl => PanelLimits.IsArabic(_view?.Culture);
    private string ValueDir => Dir_Rtl ? "rtl" : "ltr";

    protected override async Task OnParametersSetAsync()
    {
        var id = PostIdTrimmed;
        if (id is null)
        {
            _post = null;
            _view = null;
            _check = null;
            _loadedFor = null;
            return;
        }

        if (id != _loadedFor)
        {
            _loadedFor = id;
            _versionSeen = Version;
            _cultureSeen = Culture;
            _checkRequestSeen = CheckRequest;
            _check = null;
            if (await LoadPostAsync()) await RunCheckAsync();
            return;
        }

        if (Version != _versionSeen)
        {
            _versionSeen = Version;
            _cultureSeen = Culture;
            _checkRequestSeen = CheckRequest;
            // The panel's own save already read the new version and checked it.
            if (Version is null || _post is null || Version != _post.Version)
                if (await LoadPostAsync()) await RunCheckAsync();
            return;
        }

        if (!string.Equals(Culture, _cultureSeen, StringComparison.OrdinalIgnoreCase))
        {
            _cultureSeen = Culture;
            _checkRequestSeen = CheckRequest;
            await ShowLanguageAsync();
            await RunCheckAsync();
            return;
        }

        if (CheckRequest != _checkRequestSeen)
        {
            // The host saved (its version is not known here): read the post again, keeping what the editor is typing.
            _checkRequestSeen = CheckRequest;
            var typing = _form.IsDirty ? _form : null;
            if (await LoadPostAsync())
            {
                if (typing is not null) _form = typing;
                await RunCheckAsync();
            }
        }
    }

    // ---- Reading ----

    /// <summary>Reads the post from Content and fills the form in the panel's language.</summary>
    private async Task<bool> LoadPostAsync()
    {
        var id = PostIdTrimmed;
        if (id is null) return false;
        Error = null;
        try
        {
            using var response = await ContentHttp.GetAsync($"api/content/posts/{Uri.EscapeDataString(id)}");
            if (!response.IsSuccessStatusCode)
            {
                Error = ContentError(response.StatusCode, await ProblemAsync(response), reading: true);
                _post = null;
                _view = null;
                return false;
            }
            _post = PanelPost.Parse(await response.Content.ReadAsStringAsync());
        }
        catch (AccessTokenNotAvailableException ex)
        {
            ex.Redirect();
            return false;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException or FormatException)
        {
            Error = ex is HttpRequestException ? string.Format(L["The gateway is not reachable ({0})."], ex.Message) : L["Content sent a post the panel cannot read."];
            _post = null;
            _view = null;
            return false;
        }
        await ShowLanguageAsync();
        return true;
    }

    /// <summary>The form, the limits and the images for <see cref="Culture"/>.</summary>
    private async Task ShowLanguageAsync()
    {
        var post = _post;
        await LoadRulesAsync(); // before the view: no preview shows a value while the rule that hides it is on its way
        if (_post is null || !ReferenceEquals(_post, post)) return; // read again meanwhile: that read shows it
        _view = _post.In(Culture);
        _form = _view?.Form() ?? new SeoForm();
        _notice = null;
        var language = _view?.Culture ?? Culture ?? _post.OriginalLanguage;
        var limitsKey = _post.Kind + "|" + language;
        if (limitsKey != _limitsFor)
        {
            _limitsFor = limitsKey;
            try
            {
                var policy = await Api.ResolvePolicyAsync(_post.Kind, language);
                _limits = PanelLimits.From(policy, language);
                _profile = policy.Profile;
                _siteHost = policy.SiteHost;
            }
            catch (Exception ex) when (ex is SeoApiException or HttpRequestException or JsonException)
            {
                _limits = PanelLimits.StarterFor(language); // the previews still work, with the starter limits
                _profile = null;
                _siteHost = null;
            }
        }
        await LoadImagesAsync();
    }

    /// <summary>
    /// The value rules of the field version the post is made with, for the previews. A published version never changes,
    /// so they are read once for it. Without an answer from DynamicFields (not there, or not the caller's to read) the
    /// previews show the values as stored, and the next read of the post asks again.
    /// </summary>
    private async Task LoadRulesAsync()
    {
        var address = RulesAddress();
        if (address is not null && address == _rulesFrom) return;
        PanelRules? rules = null;
        string? from = null;
        if (address is not null)
        {
            try
            {
                using var response = await ContentHttp.GetAsync(address);
                if (response.IsSuccessStatusCode)
                {
                    rules = PanelRules.Read(await response.Content.ReadAsStringAsync());
                    from = address;
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or AccessTokenNotAvailableException)
            {
                // As without an answer: the values as stored.
            }
            if (address != RulesAddress()) return; // the post was read again meanwhile: that read decides
        }
        // Only now, together: until here the view on screen keeps the rules it was shown with.
        _rules = rules;
        _rulesFrom = from;
    }

    private string? RulesAddress() => _post is { SchemaId: { Length: > 0 } field } post
        ? $"api/dynamicfields/fields/{Uri.EscapeDataString(field)}/versions/{post.SchemaVersion.ToString(System.Globalization.CultureInfo.InvariantCulture)}"
        : null;

    private async Task LoadImagesAsync()
    {
        if (_view is null) return;
        foreach (var id in new[] { _form.Image(SeoKeys.OgImage), _form.Image(SeoKeys.XImage), _view.ImageId(SeoKeys.LeadImage) })
            if (id is not null && !_images.ContainsKey(id))
                _images[id] = await ImageAsync(id);
    }

    /// <summary>
    /// A preview address for a Storage image (<c>GET /api/storage/items/{id}/image</c>): the rendition nearest a social
    /// card's 1.91:1 at about 600 px wide. Null when Storage does not answer or the file has no public address.
    /// </summary>
    private async Task<ImagePreview?> ImageAsync(string id)
    {
        try
        {
            using var response = await ContentHttp.GetAsync($"api/storage/items/{Uri.EscapeDataString(id)}/image");
            if (!response.IsSuccessStatusCode) return null;
            var info = await response.Content.ReadFromJsonAsync<JsonElement>();
            return ImagePreviewOf(info, ContentHttp.BaseAddress);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or NotSupportedException or AccessTokenNotAvailableException)
        {
            return null;
        }
    }

    private static ImagePreview? ImagePreviewOf(JsonElement info, Uri? origin)
    {
        if (info.ValueKind != JsonValueKind.Object) return null;
        var width = info.TryGetProperty("width", out var w) && w.TryGetInt32(out var wv) ? wv : 0;
        var height = info.TryGetProperty("height", out var h) && h.TryGetInt32(out var hv) ? hv : 0;
        var url = SocialImages.RenditionUrl(info, origin);
        return new ImagePreview(url, width, height);
    }

    // ---- Checking ----

    private async Task RunCheckAsync()
    {
        var id = PostIdTrimmed;
        if (id is null || _checking) return;
        _checking = true;
        _checkError = null;
        StateHasChanged();
        try
        {
            var result = await Api.CheckPostAsync(new CheckRequest { PostId = id, Version = _post?.Version ?? Version, Culture = _view?.Culture ?? Culture, Displays = Displays });
            _check = CheckSummary.From(result);
        }
        catch (AccessTokenNotAvailableException ex)
        {
            ex.Redirect();
        }
        catch (Exception ex)
        {
            _checkError = ex switch
            {
                SeoApiException { StatusCode: 400 } api => ProblemOf(api.Response) ?? L["This post cannot be checked: it has no post kind, or no translation into this language."],
                SeoApiException { StatusCode: 404 } => L["The post was not found, or you may not read it."],
                SeoApiException { StatusCode: 503 } => L["Content or DynamicFields did not answer; try again in a moment."],
                _ => Describe(ex)
            };
        }
        finally
        {
            _checking = false;
            StateHasChanged();
        }
        await LoadSuggestionsAsync();
    }

    private Task ValidateAsync() => RunCheckAsync();

    // ---- Saving ----

    private async Task SaveAsync()
    {
        if (_post is null || _view is null || !CanSave || HostHasChanges || !_form.IsDirty || _saving) return;
        _saving = true;
        Error = null;
        StateHasChanged();
        try
        {
            var id = Uri.EscapeDataString(_post.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
            var (url, body) = _view.TranslationLanguage is { } language
                ? ($"api/content/posts/{id}/translations/{Uri.EscapeDataString(language)}", _post.TranslationRequest(language, _form))
                : ($"api/content/posts/{id}", _post.EditRequest(_form));
            using var content = JsonContent.Create(body);
            using var response = await ContentHttp.PutAsync(url, content);
            if (!response.IsSuccessStatusCode)
            {
                Error = ContentError(response.StatusCode, await ProblemAsync(response), reading: false);
                await MudTail.ToastAsync(Error, "error");
                return;
            }
            _post = PanelPost.Parse(await response.Content.ReadAsStringAsync());
            _versionSeen = Version; // the host passes the new version back later: no second read
            await ShowLanguageAsync();
            _notice = HostReloadsOnSave ? null : string.Format(L["Saved as version {0}. The post page still shows the version before: reload it before you change the post there."], _post.Version);
            await MudTail.ToastAsync(L["The SEO values are saved."], "success");
        }
        catch (AccessTokenNotAvailableException ex)
        {
            ex.Redirect();
            return;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException)
        {
            Error = Describe(ex);
            await MudTail.ToastAsync(Error, "error");
            return;
        }
        finally
        {
            _saving = false;
            StateHasChanged();
        }
        if (Saved.HasDelegate) await Saved.InvokeAsync(_post.Version);
        await RunCheckAsync();
    }

    private async Task DiscardAsync()
    {
        _form.Revert();
        await LoadImagesAsync();
    }

    private async Task PickImageAsync(string key)
    {
        try
        {
            var picked = await Dialogs.PickAsync(PickerCapabilities.Asset, new PickerParameters(Accept: "image/*", PublicOnly: true));
            if (picked?.Items.FirstOrDefault() is { } item)
            {
                _form.SetImage(key, item.Id);
                _images[item.Id] = item.Url is null ? await ImageAsync(item.Id) : new ImagePreview(item.Url, 0, 0);
            }
        }
        catch (ModuleDialogException)
        {
            await MudTail.ToastAsync(L["No module you can use offers a file picker."], "warning");
        }
    }

    // ---- Go to ----

    private async Task GoToAsync(FindingView finding)
    {
        if (finding.Location is not { } location) return;
        if (location.IsInPanel && location.Property is { } key)
        {
            if (key is SeoKeys.OgTitle or SeoKeys.OgDescription or SeoKeys.OgImage) _socialTab = "og";
            if (key is SeoKeys.XTitle or SeoKeys.XDescription or SeoKeys.XImage) _socialTab = "x";
            StateHasChanged();
            await Task.Yield(); // the tab renders first
            if (_fields.TryGetValue(key, out var field))
            {
                try { await field.FocusAsync(); }
                catch (InvalidOperationException) { } // not rendered (read-only, or the post's kind has no such value)
            }
            return;
        }
        if (GoTo.HasDelegate) await GoTo.InvokeAsync(location.ToString());
    }

    private bool CanGoTo(FindingView finding) =>
        finding.Location is { } location && (location.IsInPanel || GoTo.HasDelegate);

    // ---- What the previews show (their values are PreviewValues') ----

    private string? ImageUrl(string? id) => id is not null && _images.GetValueOrDefault(id) is { Url: { } url } ? url : null;

    private string? ImageSize(string? id) =>
        id is not null && _images.GetValueOrDefault(id) is { Width: > 0 } image ? $"{image.Width} × {image.Height}" : null;

    /// <summary>
    /// The site's host as the server resolves it (the profile's primary host in the post's language, another
    /// language's, else the tenant's host name), or a placeholder when none is known.
    /// </summary>
    private string SiteHost() =>
        _siteHost is { Length: > 0 } host ? host.Trim().TrimEnd('/')
        : _profile?.PrimaryHost is { Length: > 0 } primary ? primary.Trim().TrimEnd('/')
        : L["(site address)"];

    /// <summary>
    /// The address line of the search result: the site's host and the post's path. The path is the one Content says
    /// a publication now would give it in this language (its kind's URL pattern: a dated news address has the public id,
    /// not the slug); the live one in the original language; else, from a Content without patterns, the prefix and slug.
    /// </summary>
    private string AddressLine()
    {
        var host = SiteHost();
        var path = _post?.PlannedPath(_view?.Culture) is { Length: > 0 } planned
            ? planned
            : _post?.CanonicalPath is { Length: > 0 } canonical && _view?.IsOriginal == true
            ? canonical
            : "/" + string.Join('/', new[] { _post?.UrlPrefix, _view?.Slug }.Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s!.Trim('/')));
        return string.Join(" › ", new[] { host }.Concat(path.Split('/', StringSplitOptions.RemoveEmptyEntries)));
    }

    // ---- Errors ----

    private string ContentError(HttpStatusCode status, string? problem, bool reading) => status switch
    {
        HttpStatusCode.NotFound => L["The post was not found, or you may not read it."],
        HttpStatusCode.Forbidden => reading ? L["The post was not found, or you may not read it."] : L["You may not change this post now."],
        HttpStatusCode.Conflict => L["Someone saved the post meanwhile. Reload it and make your change again."],
        HttpStatusCode.Unauthorized => L["The gateway did not accept the access token. Sign in again."],
        HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity => problem ?? L["Content did not accept the values."],
        _ => $"{(int)status}: {problem ?? L["Content did not answer."]}"
    };

    private static async Task<string?> ProblemAsync(HttpResponseMessage response)
    {
        try { return ProblemOf(await response.Content.ReadAsStringAsync()); }
        catch (HttpRequestException) { return null; }
    }

    /// <summary>The <c>detail</c> (else <c>title</c>) of a problem-details body, with the first validation error if any.</summary>
    internal static string? ProblemOf(string? body)
    {
        if (string.IsNullOrWhiteSpace(body) || !body.TrimStart().StartsWith('{')) return null;
        try
        {
            if (JsonNode.Parse(body) is not JsonObject problem) return null;
            var text = PanelPost.Str(problem["detail"]) ?? PanelPost.Str(problem["title"]);
            if (problem["errors"] is JsonObject errors
                && errors.Select(e => e.Value is JsonArray list ? PanelPost.Str(list.FirstOrDefault()) : PanelPost.Str(e.Value)).FirstOrDefault(s => s is not null) is { } first)
                text = text is null ? first : $"{text} {first}";
            return text;
        }
        catch (JsonException) { return null; }
    }
}
