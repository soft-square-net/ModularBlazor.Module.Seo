using System.Net.Http.Json;
using System.Text.Json;
using System.Security.Claims;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.WebAssembly.Authentication;
using Microsoft.Extensions.Localization;
using soft.square.net.Module.Seo.Model;
using soft.square.net.ModularBlazor.Abstractions;
using soft.square.net.ModularBlazor.Abstractions.MudTail;
using soft.square.net.ModularBlazor.Abstractions.Shell;
using soft.square.net.ModularBlazor.Abstractions.Users;
using soft.square.net.WebApi.Modules.Seo.Client;

namespace soft.square.net.Module.Seo;

/// <summary>
/// What every page of this module shares: the API client on the host's "WebApi" HttpClient (the gateway, with the
/// access token), the texts (English keys, Arabic in i18n/ar.json), whether the user may change the policy,
/// one-call-at-a-time state and readable error messages.
/// </summary>
public abstract class SeoPageBase : ComponentBase, IDisposable
{
    public const string PolicyPermission = "seo.policy";

    [Inject] protected IHttpClientFactory HttpClients { get; set; } = default!;
    [Inject] protected IStringLocalizerFactory TextFactory { get; set; } = default!;
    [Inject] protected MudTailRuntime MudTail { get; set; } = default!;
    [Inject] protected NavigationManager Nav { get; set; } = default!;
    [Inject] protected IUserPermissions Permissions { get; set; } = default!;
    [Inject] protected IModuleDialogs Dialogs { get; set; } = default!;
    [Inject] protected IUserNameService UserNames { get; set; } = default!;
    [Inject] protected AuthenticationStateProvider Auth { get; set; } = default!;

    private IStringLocalizer? _l;
    private HttpClient? _http;

    /// <summary>The module's texts: <c>L["English text"]</c>.</summary>
    protected IStringLocalizer L => _l ??= TextFactory.Create(typeof(SeoPageBase));

    private HttpClient Http => _http ??= HttpClients.CreateClient(HttpClientNames.WebApi);

    /// <summary>The module's routes (/api/seo/...) reach the pool that runs the module through the gateway.</summary>
    protected SeoClient Api => new(Http);

    /// <summary>Whether the user may change the policy (the API checks it again on save).</summary>
    protected bool CanEdit => Permissions.Has(PolicyPermission);

    protected bool Busy { get; private set; }
    protected string? Error { get; set; }

    protected override void OnInitialized() => Permissions.Changed += OnPermissionsChanged;

    private void OnPermissionsChanged() => InvokeAsync(StateHasChanged);

    public virtual void Dispose()
    {
        Permissions.Changed -= OnPermissionsChanged;
        GC.SuppressFinalize(this);
    }

    /// <summary>Runs one API call: busy flag, error message and toast, and <paramref name="then"/> when it succeeded.</summary>
    protected async Task<bool> RunAsync(Func<Task> call, Func<Task>? then = null, bool toast = true)
    {
        Busy = true;
        Error = null;
        StateHasChanged();
        try
        {
            await call();
        }
        catch (AccessTokenNotAvailableException ex)
        {
            ex.Redirect(); // the session ended: sign in again and come back
            return false;
        }
        catch (Exception ex)
        {
            Error = Describe(ex);
            if (toast) await MudTail.ToastAsync(Error, "error");
            return false;
        }
        finally
        {
            Busy = false;
            StateHasChanged();
        }

        if (then is not null) await then();
        StateHasChanged();
        return true;
    }

    protected string Describe(Exception ex) => ex switch
    {
        SeoApiException { StatusCode: 400 } api when Mentions(api, "tenant") =>
            L["No tenant: the SEO policy belongs to an organisation. Sign in to one to use it."],
        SeoApiException { StatusCode: 400 } api => ProblemDetail(api) ?? L["The policy was not saved: something in it is not valid."],
        SeoApiException { StatusCode: 401 } => L["The gateway did not accept the access token. Sign in again."],
        SeoApiException { StatusCode: 403 } => L["Changing the SEO policy needs the permission seo.policy in this organisation."],
        SeoApiException { StatusCode: 404 } api => ProblemDetail(api) ?? L["Not found."],
        SeoApiException { StatusCode: 409 } api => ProblemDetail(api) ?? L["Someone saved the policy meanwhile. Reload it and make your change again."],
        SeoApiException api => $"{api.StatusCode}: {ProblemDetail(api) ?? FirstLine(api.Message)}",
        HttpRequestException http => string.Format(L["The gateway is not reachable ({0})."], http.Message),
        _ => ex.Message,
    };

    /// <summary>The rules that exist, in the order the policy page lists them.</summary>
    protected async Task<IReadOnlyList<RuleDefinition>> RulesAsync() => await Api.ListRulesAsync();

    /// <summary>
    /// The tenant's post kinds, from DynamicFields (needs dynamicfields.read); the starter kinds when they cannot be read.
    /// </summary>
    protected async Task<IReadOnlyList<string>> PostKindsAsync()
    {
        try
        {
            var kinds = await Http.GetFromJsonAsync<List<KindWire>>("api/dynamicfields/catalog/root-post-fields");
            var keys = kinds?.Select(k => k.Key).OfType<string>().Where(k => k.Length > 0).Distinct().Order().ToList();
            if (keys is { Count: > 0 }) return keys;
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or NotSupportedException or AccessTokenNotAvailableException)
        {
            // Not installed, or no dynamicfields.read: the starter kinds will do, and any key can be typed.
        }
        return Texts.StarterKinds;
    }

    private sealed record KindWire(string? Key);

    /// <summary>The "detail" (else "title") of a problem-details response body, if it is one.</summary>
    private static string? ProblemDetail(SeoApiException api)
    {
        if (string.IsNullOrWhiteSpace(api.Response) || !api.Response.TrimStart().StartsWith('{')) return null;
        try
        {
            using var json = JsonDocument.Parse(api.Response);
            foreach (var name in new[] { "detail", "title" })
                if (json.RootElement.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
                    && value.GetString() is { Length: > 0 } text)
                    return text;
        }
        catch (JsonException) { }
        return null;
    }

    private static bool Mentions(SeoApiException api, string word) =>
        (api.Response ?? "").Contains(word, StringComparison.OrdinalIgnoreCase);

    private static string? FirstLine(string? text)
        => string.IsNullOrWhiteSpace(text) ? null : text.Split('\n', 2)[0].Trim();

    private readonly Dictionary<string, string> _names = new(StringComparer.Ordinal);

    /// <summary>The signed-in user's id (the token's subject), once <see cref="LoadNamesAsync"/> ran.</summary>
    protected string? Me { get; set; }

    /// <summary>
    /// Looks up the display names of these user ids through the host's <see cref="IUserNameService"/> (one call for a
    /// page's ids; it never throws), so <see cref="Who"/> shows people by name.
    /// </summary>
    protected async Task LoadNamesAsync(IEnumerable<string?> userIds)
    {
        if (Me is null)
        {
            var user = (await Auth.GetAuthenticationStateAsync()).User;
            Me = user.FindFirst("sub")?.Value ?? user.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? "";
        }
        var wanted = userIds.Where(id => !string.IsNullOrWhiteSpace(id) && id != StarterActor && !_names.ContainsKey(id!)).Distinct().ToList();
        if (wanted.Count == 0) return;
        foreach (var (id, name) in await UserNames.ResolveAsync(wanted)) _names[id] = name;
    }

    /// <summary>Who saved the starter policy when the module was activated for the tenant (Core's SeoPolicy.StarterActor).</summary>
    public const string StarterActor = "seo:starter";

    /// <summary>
    /// A person's label: their name, "you" for the signed-in user, the SEO module for the starter policy it saved, or
    /// "unknown user" with the start of the id for an id that is not (any more) a member of the tenant.
    /// </summary>
    protected string Who(string? userId) => userId switch
    {
        null or "" => "",
        StarterActor => L["the SEO module"],
        _ when userId == Me => _names.TryGetValue(userId, out var mine) ? L["{0} (you)", mine] : L["you"],
        _ => _names.TryGetValue(userId, out var name) ? name : L["unknown user ({0})", Short(userId)]
    };

    private const char LeftToRight = (char)0x2066, PopDirection = (char)0x2069; // Unicode LRI and PDI

    /// <summary>The start of an id, as a left-to-right run of its own (so it stays whole in Arabic text).</summary>
    private static string Short(string id) => LeftToRight + (id.Length > 8 ? id[..8] + "…" : id) + PopDirection;

    protected static string When(DateTimeOffset? at) => at?.ToLocalTime().ToString("yyyy-MM-dd HH:mm") ?? "";
}
