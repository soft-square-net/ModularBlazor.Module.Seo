using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using soft.square.net.WebApi.Modules.Seo.Core.Notify;

namespace soft.square.net.WebApi.Modules.Seo.UseCases.Notify;

/// <summary>A Google service account's key, as Google's JSON file holds it. Parsed to sign a token request; never logged or returned.</summary>
public sealed record GoogleServiceAccount(string Email, string PrivateKey, string TokenUri)
{
    public const string DefaultTokenUri = "https://oauth2.googleapis.com/token";

    /// <summary>Reads a key file; null (with a reason) when it is not a service account's key.</summary>
    public static GoogleServiceAccount? Parse(string? json, out string? problem)
    {
        problem = null;
        try
        {
            using var doc = JsonDocument.Parse(json ?? "");
            var root = doc.RootElement;
            string? Get(string name) => root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            if (Get("type") != "service_account" || Get("client_email") is not { Length: > 0 } email || Get("private_key") is not { Length: > 0 } key)
            {
                problem = "This is not a Google service account key: it needs type service_account, client_email and private_key.";
                return null;
            }
            using var rsa = RSA.Create();
            rsa.ImportFromPem(key);
            return new GoogleServiceAccount(email, key, Get("token_uri") ?? DefaultTokenUri);
        }
        catch (Exception e) when (e is JsonException or ArgumentException or CryptographicException)
        {
            problem = "The service account key could not be read. Paste the whole JSON file Google gave you.";
            return null;
        }
    }
}

/// <summary>A signed-in call to a Google API: the service account's token (JWT bearer, RS256), then the call.</summary>
public static class GoogleAccess
{
    public const string SearchConsoleScope = "https://www.googleapis.com/auth/webmasters";
    public const string IndexingScope = "https://www.googleapis.com/auth/indexing";

    /// <summary>The access token for <paramref name="scope"/>, or an outcome that says why there is none.</summary>
    public static async Task<(string? Token, NotifyOutcome? Failure)> TokenAsync(HttpClient client, GoogleServiceAccount account, string scope,
        DateTimeOffset now, CancellationToken ct)
    {
        string assertion;
        try
        {
            assertion = Sign(account, scope, now);
        }
        catch (CryptographicException)
        {
            return (null, NotifyOutcome.Refused(null, "The service account's private key could not be used."));
        }
        try
        {
            using var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "urn:ietf:params:oauth:grant-type:jwt-bearer",
                ["assertion"] = assertion
            });
            using var response = await client.PostAsync(account.TokenUri, form, ct);
            var body = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode)
            {
                var outcome = NotifyOutcome.Of((int)response.StatusCode, body);
                return (null, outcome with { Answer = "Google would not give a token: " + outcome.Answer });
            }
            using var doc = JsonDocument.Parse(body);
            return doc.RootElement.TryGetProperty("access_token", out var t) && t.GetString() is { Length: > 0 } token
                ? (token, null)
                : (null, NotifyOutcome.Refused((int)response.StatusCode, "Google's token answer had no access_token."));
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException && !ct.IsCancellationRequested)
        {
            return (null, NotifyOutcome.TryLater(null, "The call for a token failed: " + e.Message));
        }
    }

    private static string Sign(GoogleServiceAccount account, string scope, DateTimeOffset now)
    {
        static string B64(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var header = B64(Encoding.UTF8.GetBytes("""{"alg":"RS256","typ":"JWT"}"""));
        var claims = B64(JsonSerializer.SerializeToUtf8Bytes(new
        {
            iss = account.Email,
            scope,
            aud = account.TokenUri,
            iat = now.ToUnixTimeSeconds(),
            exp = now.AddMinutes(30).ToUnixTimeSeconds()
        }));
        using var rsa = RSA.Create();
        rsa.ImportFromPem(account.PrivateKey);
        var signature = rsa.SignData(Encoding.ASCII.GetBytes($"{header}.{claims}"), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return $"{header}.{claims}.{B64(signature)}";
    }

    public static async Task<(GoogleServiceAccount? Account, NotifyOutcome? Failure)> AccountAsync(NotifyRequest request, INotifySecrets secrets,
        CancellationToken ct)
    {
        if (request.Settings.GoogleCredentialRef is null
            || await secrets.RevealAsync(request.TenantId, NotifyHandlersSubjects.Google, request.Settings.GoogleCredentialRef, ct) is not { } json)
            return (null, NotifyOutcome.Refused(null, "There is no Google service account key; paste it on the Search engines page."));
        return GoogleServiceAccount.Parse(json, out var problem) is { } account
            ? (account, null)
            : (null, NotifyOutcome.Refused(null, problem ?? "The service account key could not be read."));
    }

    public static HttpRequestMessage Authorized(HttpMethod method, string uri, string token)
    {
        var message = new HttpRequestMessage(method, uri);
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return message;
    }
}

/// <summary>The secrets' subjects.</summary>
public static class NotifyHandlersSubjects
{
    public const string Google = "google";
}

/// <summary>
/// Google's Search Console API: submits the site's sitemap and news sitemap again (<c>PUT /webmasters/v3/sites/{property}/sitemaps/{url}</c>),
/// which is how Google is told a sitemap changed now that the ping address is gone. The service account must be an owner
/// of the property in Search Console. It does not index a page at once; Google crawls what the sitemap lists on its own schedule.
/// </summary>
public sealed class SearchConsoleEngine(IHttpClientFactory http, INotifySecrets secrets, TimeProvider clock) : INotifyEngine
{
    public const string Endpoint = "https://www.googleapis.com/webmasters/v3/sites";

    public string Name => NotifyEngines.SearchConsole;

    public async Task<NotifyOutcome> SendAsync(NotifyRequest request, CancellationToken ct)
    {
        if (request.Sitemaps.Count == 0) return NotifyOutcome.Refused(null, "The site lists no sitemap.");
        var (account, failure) = await GoogleAccess.AccountAsync(request, secrets, ct);
        if (account is null) return failure!;
        var client = http.CreateClient(IndexNowEngine.ClientName);
        var (token, tokenFailure) = await GoogleAccess.TokenAsync(client, account, GoogleAccess.SearchConsoleScope, clock.GetUtcNow(), ct);
        if (token is null) return tokenFailure!;

        var property = request.Settings.SearchConsoleProperty ?? request.SiteBase + "/";
        var answers = new List<string>();
        NotifyOutcome? worst = null;
        var status = 200;
        foreach (var sitemap in request.Sitemaps)
        {
            NotifyOutcome outcome;
            try
            {
                using var message = GoogleAccess.Authorized(HttpMethod.Put,
                    $"{Endpoint}/{Uri.EscapeDataString(property)}/sitemaps/{Uri.EscapeDataString(sitemap)}", token);
                using var response = await client.SendAsync(message, ct);
                outcome = NotifyOutcome.Of((int)response.StatusCode, await response.Content.ReadAsStringAsync(ct));
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
            {
                outcome = NotifyOutcome.TryLater(null, "The call failed: " + e.Message);
            }
            answers.Add($"{sitemap}: {outcome.Answer}");
            status = outcome.Status ?? status;
            if (!outcome.Ok && (worst is null || (outcome.Retry && !worst.Retry))) worst = outcome;
        }
        var text = string.Join(" | ", answers);
        return worst is null ? NotifyOutcome.Taken(status, text) : worst with { Answer = text };
    }
}

/// <summary>
/// Google's Indexing API (<c>POST indexing.googleapis.com/v3/urlNotifications:publish</c>), one call per address. Google
/// supports it only for job posting and livestream (broadcast event) pages, so it is off by default and a news site should
/// leave it off: it is the tenant's choice and risk. At most <see cref="MaxUrls"/> addresses per notification (the API's
/// default quota is 200 a day).
/// </summary>
public sealed class IndexingApiEngine(IHttpClientFactory http, INotifySecrets secrets, TimeProvider clock) : INotifyEngine
{
    public const string Endpoint = "https://indexing.googleapis.com/v3/urlNotifications:publish";
    public const int MaxUrls = 50;

    public string Name => NotifyEngines.IndexingApi;

    public async Task<NotifyOutcome> SendAsync(NotifyRequest request, CancellationToken ct)
    {
        var calls = request.Updated.Select(u => (Url: u, Type: "URL_UPDATED")).Concat(request.Deleted.Select(u => (Url: u, Type: "URL_DELETED")))
            .Take(MaxUrls).ToList();
        if (calls.Count == 0) return NotifyOutcome.Refused(null, "There was no address to send.");
        var (account, failure) = await GoogleAccess.AccountAsync(request, secrets, ct);
        if (account is null) return failure!;
        var client = http.CreateClient(IndexNowEngine.ClientName);
        var (token, tokenFailure) = await GoogleAccess.TokenAsync(client, account, GoogleAccess.IndexingScope, clock.GetUtcNow(), ct);
        if (token is null) return tokenFailure!;

        var done = 0;
        NotifyOutcome? worst = null;
        foreach (var (url, type) in calls)
        {
            NotifyOutcome outcome;
            try
            {
                using var message = GoogleAccess.Authorized(HttpMethod.Post, Endpoint, token);
                message.Content = JsonContent.Create(new { url, type });
                using var response = await client.SendAsync(message, ct);
                outcome = NotifyOutcome.Of((int)response.StatusCode, await response.Content.ReadAsStringAsync(ct));
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
            {
                outcome = NotifyOutcome.TryLater(null, "The call failed: " + e.Message);
            }
            if (outcome.Ok) done++;
            else if (worst is null || (outcome.Retry && !worst.Retry)) worst = outcome;
            // A quota or permission answer will not change for the next address: stop here.
            if (worst is { Status: 403 or 429 }) break;
        }
        return worst is null
            ? NotifyOutcome.Taken(200, $"{done} address(es) sent.")
            : worst with { Answer = $"{done} of {calls.Count} address(es) sent. {worst.Answer}" };
    }
}
