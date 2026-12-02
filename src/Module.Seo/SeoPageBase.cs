using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.WebAssembly.Authentication;
using Microsoft.Extensions.Localization;
using soft.square.net.Module.Seo.Model;
using soft.square.net.ModularBlazor.Abstractions;
using soft.square.net.ModularBlazor.Abstractions.MudTail;
using soft.square.net.ModularBlazor.Abstractions.Shell;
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

    protected static string When(DateTimeOffset? at) => at?.ToLocalTime().ToString("yyyy-MM-dd HH:mm") ?? "";
}
