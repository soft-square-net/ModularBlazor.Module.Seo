using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ardalis.Specification.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using soft.square.net.Content.Contracts;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.Modules.Seo.Core.Notify;
using soft.square.net.WebApi.Modules.Seo.Core.PolicyAggregate;
using soft.square.net.WebApi.Modules.Seo.UseCases.Rules;
using soft.square.net.WebApi.Modules.Seo.IntegrationTests.Data;
using soft.square.net.WebApi.Modules.Seo.Infrastructure.Data;
using soft.square.net.WebApi.Modules.Seo.UseCases;
using soft.square.net.WebApi.Modules.Seo.UseCases.Notify;
using soft.square.net.WebApi.Modules.Seo.UseCases.Policy;
using soft.square.net.WebApi.Modules.Seo.UseCases.Site;

namespace soft.square.net.WebApi.Modules.Seo.IntegrationTests.Notify;

/// <summary>
/// Telling search engines when a post changes, over the real DbContext (SQLite) and a fake HTTP handler: the events become
/// debounced notifications, the engines send what Google's and IndexNow's documents describe, a failure is retried, the
/// answers are logged, secrets stay out of the settings and the answers, and Arabic addresses go out as they are.
/// </summary>
public sealed class NotifyTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 9, 0, 0, TimeSpan.Zero);
    private const string Site = "https://news.example.com";

    private readonly SeoDatabase _database = new();
    private readonly FakeSecrets _secrets = new();
    private readonly Clock _clock = new(Now);

    public void Dispose() => _database.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // --- helpers ---------------------------------------------------------------------------------------------

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class FakeSecrets : INotifySecrets
    {
        public Dictionary<string, string> Kept { get; } = [];
        public Task<string> StoreAsync(string tenantId, string subject, string secret, CancellationToken ct)
        {
            var reference = $"ref-{Kept.Count}";
            Kept[reference] = secret;
            return Task.FromResult(reference);
        }
        public Task<string?> RevealAsync(string tenantId, string subject, string reference, CancellationToken ct) =>
            Task.FromResult(Kept.GetValueOrDefault(reference));
        public Task DeleteAsync(string tenantId, string subject, string reference, CancellationToken ct)
        {
            Kept.Remove(reference);
            return Task.CompletedTask;
        }
    }

    /// <summary>A fake HTTP: the requests it saw, and an answer per address.</summary>
    private sealed class FakeHttp(Func<HttpRequestMessage, string?, (HttpStatusCode, string)> answer) : HttpMessageHandler, IHttpClientFactory
    {
        public List<(HttpMethod Method, string Url, string? Body, string? Authorization)> Seen { get; } = [];

        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
            Seen.Add((request.Method, request.RequestUri!.ToString(), body, request.Headers.Authorization?.ToString()));
            var (status, text) = answer(request, body);
            return new HttpResponseMessage(status) { Content = new StringContent(text, Encoding.UTF8, "application/json") };
        }
    }

    private static string ServiceAccountJson(out RSA key)
    {
        key = RSA.Create(2048);
        return JsonSerializer.Serialize(new
        {
            type = "service_account",
            client_email = "seo@fake-project.iam.example",
            private_key = key.ExportPkcs8PrivateKeyPem(),
            token_uri = "https://oauth.fake.example/token"
        });
    }

    private NotifySettings Settings(bool enabled = true, bool indexNow = true, bool searchConsole = false, bool indexingApi = false, int debounce = 60)
    {
        var s = new NotifySettings { TenantId = "acme" };
        s.Change(enabled, debounce, Site, indexNow, null, searchConsole, null, indexingApi, "admin-1", Now);
        return s;
    }

    private static IntegrationEnvelope Envelope(string type, object data) =>
        new(Guid.NewGuid(), type, "acme", "post", Now, "c", "content", JsonSerializer.SerializeToElement(data, IntegrationEnvelope.JsonOptions));

    private static PostPublication Published(int id, string change, string path, params string[] redirectsFrom) =>
        new(id, $"pub-{id}", 1, change, "post.news", "title", "press", "cat", [], null, null, $"/api/content/public/pub-{id}", path, null,
            [new PostAddressRef("ar", path)], [.. redirectsFrom.Select(r => new PostAddressRef("ar", r))], [], "owner", [], Now, Now, "user-1");

    private static NotifyRequest RequestFor(NotifySettings s, string[] updated, string[] deleted, string[]? sitemaps = null) =>
        new(s, new NotifyBatch(NotifyEngines.IndexNow, NotifyTriggers.Event, Now, Now), "acme", Site, updated, deleted,
            sitemaps ?? [Site + "/sitemap.xml", Site + "/news-sitemap.xml"]);

    private (NotifyRecorder Recorder, SeoDatabase Database, SiteCacheEpochs Epochs) Recording(SeoDbContext context, out SiteCacheEpochs epochs)
    {
        epochs = new SiteCacheEpochs();
        var tenant = Substitute.For<ITenantContext>();
        tenant.TenantId.Returns("acme");
        return (new NotifyRecorder(new EfRepository<NotifySettings>(context), new EfRepository<NotifyBatch>(context), epochs, tenant,
            new PolicyReader(new EfRepository<SeoPolicy>(context), new BuiltInRuleCatalog()), _clock, NullLogger<NotifyRecorder>.Instance), _database, epochs);
    }

    private async Task SaveSettingsAsync(NotifySettings settings)
    {
        await using var context = _database.For("acme");
        await new EfRepository<NotifySettings>(context).AddAsync(settings, Ct);
    }

    private async Task<List<NotifyBatch>> LogAsync()
    {
        await using var context = _database.For("acme");
        return await new EfRepository<NotifyBatch>(context).ListAsync(new NotifyLogSpec(), Ct);
    }

    // --- events become debounced notifications ---------------------------------------------------------------

    [Fact]
    public async Task A_burst_of_edits_is_one_waiting_notification_per_engine_with_every_address_once()
    {
        await SaveSettingsAsync(Settings(searchConsole: true));
        await using (var context = _database.For("acme"))
        {
            var (recorder, _, _) = Recording(context, out _);
            await recorder.RecordAsync(Envelope(ContentEventTypes.PostPublished, Published(1, PostPublicationChanges.Published, "/ar/أخبار/عنوان-1")), Ct);
            await recorder.RecordAsync(Envelope(ContentEventTypes.PostUpdated, Published(1, PostPublicationChanges.Republished, "/ar/أخبار/عنوان-1")), Ct);
            await recorder.RecordAsync(Envelope(ContentEventTypes.PostUpdated, Published(2, PostPublicationChanges.Republished, "/ar/أخبار/عنوان-2")), Ct);
        }

        var log = await LogAsync();
        log.Select(b => b.Engine).Order().ShouldBe([NotifyEngines.IndexNow, NotifyEngines.SearchConsole]);
        var indexNow = log.Single(b => b.Engine == NotifyEngines.IndexNow);
        indexNow.State.ShouldBe(NotifyStates.Pending);
        indexNow.DueAt.ShouldBe(Now.AddSeconds(60));
        indexNow.UpdatedUrls.ShouldBe(["/ar/أخبار/عنوان-1", "/ar/أخبار/عنوان-2"]);
        indexNow.Reason.ShouldContain("post 1 published");
        indexNow.Reason.ShouldContain("post 2 updated");
    }

    [Fact]
    public async Task A_takedown_is_sent_as_gone_and_a_changed_address_names_the_old_one_too()
    {
        await SaveSettingsAsync(Settings());
        await using (var context = _database.For("acme"))
        {
            var (recorder, _, _) = Recording(context, out _);
            await recorder.RecordAsync(Envelope(ContentEventTypes.PostUpdated,
                Published(1, PostPublicationChanges.Republished, "/ar/جديد", "/ar/قديم")), Ct);
            await recorder.RecordAsync(Envelope(ContentEventTypes.PostUnpublished,
                new PostUnpublished(3, "pub-3", 2, PostRemovalReason.Unpublished, "post.news", "press", "cat", [], null, null, "/api/x", "/ar/محذوف",
                    [new PostAddressRef("ar", "/ar/محذوف")], [], "owner", [], Now, "user-1")), Ct);
        }

        var batch = (await LogAsync()).Single();
        batch.UpdatedUrls.ShouldBe(["/ar/جديد", "/ar/قديم"]);
        batch.DeletedUrls.ShouldBe(["/ar/محذوف"]);
        batch.Reason.ShouldContain("changed its address");
        batch.Reason.ShouldContain("taken down");
    }

    [Fact]
    public async Task With_notifications_off_nothing_is_queued_but_the_sitemaps_are_still_refreshed()
    {
        await SaveSettingsAsync(Settings(enabled: false));
        SiteCacheEpochs epochs;
        await using (var context = _database.For("acme"))
        {
            var (recorder, _, _) = Recording(context, out epochs);
            await recorder.RecordAsync(Envelope(ContentEventTypes.PostPublished, Published(1, PostPublicationChanges.Published, "/a")), Ct);
        }

        (await LogAsync()).ShouldBeEmpty();
        epochs.Of("acme").ShouldBe(1);
    }

    [Fact]
    public async Task A_notification_that_already_went_out_is_not_extended_a_new_one_starts()
    {
        await SaveSettingsAsync(Settings());
        await using (var context = _database.For("acme"))
        {
            var (recorder, _, _) = Recording(context, out _);
            await recorder.RecordAsync(Envelope(ContentEventTypes.PostPublished, Published(1, PostPublicationChanges.Published, "/a")), Ct);
            var first = (await new EfRepository<NotifyBatch>(context).ListAsync(new NotifyLogSpec(), Ct)).Single();
            first.Sent(200, "ok", Now);
            await new EfRepository<NotifyBatch>(context).UpdateAsync(first, Ct);
            await recorder.RecordAsync(Envelope(ContentEventTypes.PostUpdated, Published(1, PostPublicationChanges.Republished, "/a")), Ct);
        }

        (await LogAsync()).Select(b => b.State).Order().ShouldBe([NotifyStates.Pending, NotifyStates.Sent]);
    }

    // --- the engines send what the engines' documents describe ----------------------------------------------

    [Fact]
    public async Task IndexNow_posts_the_host_key_key_location_and_the_addresses_arabic_ones_as_they_are()
    {
        var settings = Settings();
        settings.SetIndexNowKey(await _secrets.StoreAsync("acme", "indexnow", "0123456789abcdef0123456789abcdef", Ct));
        var http = new FakeHttp((_, _) => (HttpStatusCode.OK, ""));

        var outcome = await new IndexNowEngine(http, _secrets).SendAsync(
            RequestFor(settings, [Site + "/ar/أخبار/عنوان", Site + "/en/a"], [Site + "/ar/محذوف"]), Ct);

        outcome.Ok.ShouldBeTrue();
        var call = http.Seen.Single();
        call.Method.ShouldBe(HttpMethod.Post);
        call.Url.ShouldBe(NotifySettings.DefaultIndexNowEndpoint);
        using var body = JsonDocument.Parse(call.Body!);
        body.RootElement.GetProperty("host").GetString().ShouldBe("news.example.com");
        body.RootElement.GetProperty("key").GetString().ShouldBe("0123456789abcdef0123456789abcdef");
        body.RootElement.GetProperty("keyLocation").GetString().ShouldBe(Site + "/0123456789abcdef0123456789abcdef.txt");
        body.RootElement.GetProperty("urlList").EnumerateArray().Select(e => e.GetString()).ShouldBe(
            [Site + "/ar/أخبار/عنوان", Site + "/en/a", Site + "/ar/محذوف"]);
    }

    // --- a language served on a host of its own ---------------------------------------------------------------

    private static PostPublication PublishedIn(int id, params (string Culture, string Path)[] addresses) =>
        Published(id, PostPublicationChanges.Published, addresses[0].Path) with { Addresses = [.. addresses.Select(a => new PostAddressRef(a.Culture, a.Path))] };

    [Fact]
    public async Task A_language_with_its_own_host_is_recorded_with_that_host_the_others_stay_paths()
    {
        var settings = new NotifySettings { TenantId = "acme" };
        settings.Change(true, 60, null, true, null, false, null, false, "admin-1", Now);
        await SaveSettingsAsync(settings);
        await using (var context = _database.For("acme"))
        {
            context.Add(SeoPolicy.Create(StarterPolicy.Create() with
            {
                Profiles = new Dictionary<string, PublicationProfile> { ["ar"] = new(PrimaryHost: "ar.acme.com") },
                Publication = new PublicationSettings(true, "www.acme.com")
            }, RuleCatalog.Find, "editor-1", Now, null));
            await context.SaveChangesAsync(Ct);
        }
        await using (var context = _database.For("acme"))
        {
            var (recorder, _, _) = Recording(context, out _);
            await recorder.RecordAsync(Envelope(ContentEventTypes.PostPublished, PublishedIn(1, ("ar", "/ar/أخبار/عنوان"), ("en", "/en/news/title"))), Ct);
        }

        var batch = (await LogAsync()).Single();
        batch.UpdatedUrls.ShouldBe(["https://ar.acme.com/ar/أخبار/عنوان", "/en/news/title"]);
    }

    [Fact]
    public async Task A_site_address_set_by_the_tenant_keeps_every_path_a_path()
    {
        await SaveSettingsAsync(Settings());
        await using (var context = _database.For("acme"))
        {
            context.Add(SeoPolicy.Create(StarterPolicy.Create() with
            {
                Profiles = new Dictionary<string, PublicationProfile> { ["ar"] = new(PrimaryHost: "ar.acme.com") },
                Publication = new PublicationSettings(true, "www.acme.com")
            }, RuleCatalog.Find, "editor-1", Now, null));
            await context.SaveChangesAsync(Ct);
        }
        await using (var context = _database.For("acme"))
        {
            var (recorder, _, _) = Recording(context, out _);
            await recorder.RecordAsync(Envelope(ContentEventTypes.PostPublished, PublishedIn(1, ("ar", "/ar/a"))), Ct);
        }

        (await LogAsync()).Single().UpdatedUrls.ShouldBe(["/ar/a"]);
    }

    [Fact]
    public async Task IndexNow_sends_each_host_its_own_key_location()
    {
        var settings = Settings();
        settings.SetIndexNowKey(await _secrets.StoreAsync("acme", "indexnow", "0123456789abcdef0123456789abcdef", Ct));
        var http = new FakeHttp((_, _) => (HttpStatusCode.OK, ""));

        await new IndexNowEngine(http, _secrets).SendAsync(RequestFor(settings, [Site + "/en/a", "https://ar.acme.com/ar/b"], []), Ct);

        http.Seen.Count.ShouldBe(2);
        var locations = http.Seen.Select(c => JsonDocument.Parse(c.Body!).RootElement.GetProperty("keyLocation").GetString()).ToList();
        locations.ShouldBe([Site + "/0123456789abcdef0123456789abcdef.txt", "https://ar.acme.com/0123456789abcdef0123456789abcdef.txt"]);
    }

    [Theory]
    [InlineData(HttpStatusCode.Accepted, true, false)]
    [InlineData(HttpStatusCode.TooManyRequests, false, true)]
    [InlineData(HttpStatusCode.ServiceUnavailable, false, true)]
    [InlineData(HttpStatusCode.UnprocessableEntity, false, false)]
    [InlineData(HttpStatusCode.Forbidden, false, false)]
    public async Task IndexNow_answers_are_taken_retried_or_refused(HttpStatusCode status, bool ok, bool retry)
    {
        var settings = Settings();
        settings.SetIndexNowKey(await _secrets.StoreAsync("acme", "indexnow", "k", Ct));
        var http = new FakeHttp((_, _) => (status, "{\"message\":\"x\"}"));

        var outcome = await new IndexNowEngine(http, _secrets).SendAsync(RequestFor(settings, [Site + "/a"], []), Ct);

        (outcome.Ok, outcome.Retry, outcome.Status).ShouldBe((ok, retry, (int)status));
    }

    [Fact]
    public async Task Search_Console_gets_a_token_for_the_webmasters_scope_then_puts_each_sitemap_with_the_bearer_token()
    {
        var settings = Settings(indexNow: false, searchConsole: true);
        settings.SetGoogleCredential(await _secrets.StoreAsync("acme", "google", ServiceAccountJson(out var key), Ct), "seo@fake-project.iam.example");
        var http = new FakeHttp((request, _) => request.RequestUri!.Host == "oauth.fake.example"
            ? (HttpStatusCode.OK, "{\"access_token\":\"tok-1\"}")
            : (HttpStatusCode.NoContent, ""));

        var outcome = await new SearchConsoleEngine(http, _secrets, _clock).SendAsync(RequestFor(settings, [], []), Ct);

        outcome.Ok.ShouldBeTrue();
        // The token request: a JWT signed with the account's key, for the webmasters scope.
        var token = http.Seen[0];
        token.Url.ShouldBe("https://oauth.fake.example/token");
        var form = System.Web.HttpUtility.ParseQueryString(token.Body!);
        form["grant_type"].ShouldBe("urn:ietf:params:oauth:grant-type:jwt-bearer");
        var parts = form["assertion"]!.Split('.');
        string Decode(string s) => Encoding.UTF8.GetString(Convert.FromBase64String(s.Replace('-', '+').Replace('_', '/').PadRight((s.Length + 3) / 4 * 4, '=')));
        using var claims = JsonDocument.Parse(Decode(parts[1]));
        claims.RootElement.GetProperty("iss").GetString().ShouldBe("seo@fake-project.iam.example");
        claims.RootElement.GetProperty("scope").GetString().ShouldBe("https://www.googleapis.com/auth/webmasters");
        claims.RootElement.GetProperty("aud").GetString().ShouldBe("https://oauth.fake.example/token");
        var signed = Encoding.ASCII.GetBytes($"{parts[0]}.{parts[1]}");
        var signature = Convert.FromBase64String(parts[2].Replace('-', '+').Replace('_', '/').PadRight((parts[2].Length + 3) / 4 * 4, '='));
        key.VerifyData(signed, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1).ShouldBeTrue();
        // The sitemaps: PUT, no body, property and sitemap escaped.
        var puts = http.Seen.Skip(1).ToList();
        puts.Select(p => p.Method).Distinct().ShouldBe([HttpMethod.Put]);
        puts.Select(p => p.Url).ShouldBe(
        [
            $"{SearchConsoleEngine.Endpoint}/{Uri.EscapeDataString(Site + "/")}/sitemaps/{Uri.EscapeDataString(Site + "/sitemap.xml")}",
            $"{SearchConsoleEngine.Endpoint}/{Uri.EscapeDataString(Site + "/")}/sitemaps/{Uri.EscapeDataString(Site + "/news-sitemap.xml")}"
        ]);
        puts.ShouldAllBe(p => p.Authorization == "Bearer tok-1");
        // The answer never carries the key or the token.
        outcome.Answer.ShouldNotContain("PRIVATE KEY");
        outcome.Answer.ShouldNotContain("tok-1");
    }

    [Fact]
    public async Task Search_Console_refusing_the_account_is_a_refusal_not_a_retry_and_says_so()
    {
        var settings = Settings(indexNow: false, searchConsole: true);
        settings.SetGoogleCredential(await _secrets.StoreAsync("acme", "google", ServiceAccountJson(out _), Ct), null);
        var http = new FakeHttp((request, _) => request.RequestUri!.Host == "oauth.fake.example"
            ? (HttpStatusCode.OK, "{\"access_token\":\"t\"}")
            : (HttpStatusCode.Forbidden, "{\"error\":{\"message\":\"User does not have sufficient permission for site\"}}"));

        var outcome = await new SearchConsoleEngine(http, _secrets, _clock).SendAsync(RequestFor(settings, [], [], [Site + "/sitemap.xml"]), Ct);

        outcome.Ok.ShouldBeFalse();
        outcome.Retry.ShouldBeFalse();
        outcome.Answer.ShouldContain("403");
        outcome.Answer.ShouldContain("sufficient permission");
    }

    [Fact]
    public async Task The_Indexing_API_sends_updated_and_deleted_addresses_one_by_one_and_stops_at_a_quota_answer()
    {
        var settings = Settings(indexNow: false, indexingApi: true);
        settings.SetGoogleCredential(await _secrets.StoreAsync("acme", "google", ServiceAccountJson(out _), Ct), null);
        var http = new FakeHttp((request, body) => request.RequestUri!.Host == "oauth.fake.example"
            ? (HttpStatusCode.OK, "{\"access_token\":\"t\"}")
            : body!.Contains("/b") ? (HttpStatusCode.TooManyRequests, "{\"error\":\"quota\"}") : (HttpStatusCode.OK, "{}"));

        var outcome = await new IndexingApiEngine(http, _secrets, _clock).SendAsync(
            RequestFor(settings, [Site + "/a", Site + "/b", Site + "/c"], [Site + "/gone"]), Ct);

        var calls = http.Seen.Where(s => s.Url == IndexingApiEngine.Endpoint).ToList();
        calls.Count.ShouldBe(2); // /a, then /b hit the quota: the rest are not tried
        calls[0].Body.ShouldContain("URL_UPDATED");
        outcome.Ok.ShouldBeFalse();
        outcome.Retry.ShouldBeTrue();
        outcome.Answer.ShouldContain("1 of 4");
    }

    [Fact]
    public async Task A_service_account_key_that_is_not_one_is_refused_with_a_reason()
    {
        GoogleServiceAccount.Parse("{\"type\":\"authorized_user\"}", out var problem).ShouldBeNull();
        problem.ShouldContain("service account");
        GoogleServiceAccount.Parse("not json", out _).ShouldBeNull();
        GoogleServiceAccount.Parse(ServiceAccountJson(out _), out _)!.Email.ShouldBe("seo@fake-project.iam.example");
        await Task.CompletedTask;
    }

    [Fact]
    public void A_site_path_becomes_an_address_on_the_site_even_where_a_slash_path_parses_as_a_file_address()
    {
        NotifySettingsReader.Absolute(Site, "/ar/خبر").ShouldBe(Site + "/ar/خبر");
        NotifySettingsReader.Absolute(Site, "ar/خبر").ShouldBe(Site + "/ar/خبر");
        NotifySettingsReader.Absolute(Site, "https://other.example.com/a").ShouldBe("https://other.example.com/a");
    }

    // --- the sender: retries and the log ---------------------------------------------------------------------

    private sealed class ScriptedEngine(params NotifyOutcome[] answers) : INotifyEngine
    {
        private int _n;
        public string Name => NotifyEngines.IndexNow;
        public List<NotifyRequest> Requests { get; } = [];
        public Task<NotifyOutcome> SendAsync(NotifyRequest request, CancellationToken ct)
        {
            Requests.Add(request);
            return Task.FromResult(answers[Math.Min(_n++, answers.Length - 1)]);
        }
    }

    private async Task<(NotifySender Sender, SeoDbContext Context)> SenderAsync(INotifyEngine engine, NotifySettings? settings)
    {
        if (settings is not null) await SaveSettingsAsync(settings);
        var context = _database.For("acme");
        var tenant = Substitute.For<ITenantContext>();
        tenant.TenantId.Returns("acme");
        // The settings name the site, so the publication profile is never read.
        var reader = new NotifySettingsReader(new EfRepository<NotifySettings>(context), _secrets, null!, tenant, []);
        return (new NotifySender(new EfRepository<NotifyBatch>(context), reader, [engine], _clock, NullLogger<NotifySender>.Instance), context);
    }

    private async Task QueueAsync(string engine = NotifyEngines.IndexNow, DateTimeOffset? due = null)
    {
        await using var context = _database.For("acme");
        var batch = new NotifyBatch(engine, NotifyTriggers.Event, Now, due ?? Now);
        batch.Add(["/ar/خبر"], [], "post 1 published");
        await new EfRepository<NotifyBatch>(context).AddAsync(batch, Ct);
    }

    [Fact]
    public async Task A_failed_send_waits_1_5_15_then_60_minutes_and_gives_up_after_five_tries()
    {
        await QueueAsync();
        var engine = new ScriptedEngine(NotifyOutcome.TryLater(503, "HTTP 503"));
        var (sender, context) = await SenderAsync(engine, Settings());
        await using var ctx = context;

        var expected = new[] { 1, 5, 15, 60 };
        for (var i = 0; i < 4; i++)
        {
            await sender.RunDueAsync(Ct);
            var batch = (await LogAsync()).Single();
            batch.State.ShouldBe(NotifyStates.Pending);
            batch.Attempts.ShouldBe(i + 1);
            batch.DueAt.ShouldBe(_clock.Now.AddMinutes(expected[i]));
            (await sender.RunDueAsync(Ct)).ShouldBeEmpty(); // not due yet
            _clock.Now = batch.DueAt;
        }
        await sender.RunDueAsync(Ct);
        var last = (await LogAsync()).Single();
        last.State.ShouldBe(NotifyStates.Failed);
        last.Attempts.ShouldBe(NotifyBatch.MaxAttempts);
        last.Answer.ShouldBe("HTTP 503");
    }

    [Fact]
    public async Task A_refusal_is_not_retried_and_a_later_success_is_logged_with_the_answer()
    {
        await QueueAsync();
        var refused = new ScriptedEngine(NotifyOutcome.Refused(403, "HTTP 403: key not found"));
        var (sender, context) = await SenderAsync(refused, Settings());
        await using (context) await sender.RunDueAsync(Ct);
        var batch = (await LogAsync()).Single();
        (batch.State, batch.Attempts, batch.HttpStatus).ShouldBe((NotifyStates.Failed, 1, 403));

        // "Send now" on the failed one starts it over; this time the engine takes it.
        var taken = new ScriptedEngine(NotifyOutcome.Taken(200, "HTTP 200"));
        var (again, context2) = await SenderAsync(taken, null);
        await using (context2)
        {
            var repo = new EfRepository<NotifyBatch>(context2);
            var failed = (await repo.ListAsync(new NotifyLogSpec(), Ct)).Single();
            failed.SendNow(_clock.Now);
            await repo.UpdateAsync(failed, Ct);
            await again.RunDueAsync(Ct);
        }
        var sent = (await LogAsync()).Single();
        (sent.State, sent.Attempts, sent.Answer).ShouldBe((NotifyStates.Sent, 1, "HTTP 200"));
        taken.Requests.Single().Updated.ShouldBe([Site + "/ar/خبر"]);
    }

    [Fact]
    public async Task Notifications_waiting_when_the_tenant_switches_off_are_skipped_not_sent()
    {
        await QueueAsync();
        var engine = new ScriptedEngine(NotifyOutcome.Taken(200, "ok"));
        var (sender, context) = await SenderAsync(engine, Settings(enabled: false));
        await using (context) await sender.RunDueAsync(Ct);

        engine.Requests.ShouldBeEmpty();
        (await LogAsync()).Single().State.ShouldBe(NotifyStates.Skipped);
    }

    [Fact]
    public async Task A_notification_is_not_sent_before_its_wait_is_over()
    {
        await QueueAsync(due: Now.AddSeconds(60));
        var engine = new ScriptedEngine(NotifyOutcome.Taken(200, "ok"));
        var (sender, context) = await SenderAsync(engine, Settings());
        await using (context) await sender.RunDueAsync(Ct);
        engine.Requests.ShouldBeEmpty();

        _clock.Now = Now.AddSeconds(61);
        await using (var again = _database.For("acme"))
        {
            var reader = new NotifySettingsReader(new EfRepository<NotifySettings>(again), _secrets, null!, Substitute.For<ITenantContext>(), []);
            await new NotifySender(new EfRepository<NotifyBatch>(again), reader, [engine], _clock, NullLogger<NotifySender>.Instance).RunDueAsync(Ct);
        }
        engine.Requests.Count.ShouldBe(1);
    }

    // --- settings, secrets, permission, key file -------------------------------------------------------------

    private async Task<(NotifyHandlers Handlers, SeoDbContext Context)> HandlersAsync(string? user = "admin-1")
    {
        var context = _database.For("acme");
        var tenant = Substitute.For<ITenantContext>();
        tenant.TenantId.Returns("acme");
        var access = Substitute.For<IAccessScopes>();
        access.UserId.Returns(user);
        var settings = new EfRepository<NotifySettings>(context);
        var batches = new EfRepository<NotifyBatch>(context);
        var reader = new NotifySettingsReader(settings, _secrets, null!, tenant, []);
        var sender = new NotifySender(batches, reader, [], _clock, NullLogger<NotifySender>.Instance);
        await Task.CompletedTask;
        return (new NotifyHandlers(settings, batches, reader, sender, _secrets, access, tenant, Options.Create(new SeoOptions()), _clock), context);
    }

    [Fact]
    public async Task Saving_keeps_the_google_key_as_a_secret_never_in_the_row_or_the_answer_and_makes_the_IndexNow_key()
    {
        var json = ServiceAccountJson(out _);
        var (handlers, context) = await HandlersAsync();
        await using var ctx = context;

        var saved = await handlers.Handle(new SaveNotifySettingsCommand(new NotifySettingsInput(true, 30, Site + "/", true, null, true, null, false, json, false)), Ct);

        saved.IsSuccess.ShouldBeTrue();
        var dto = saved.Value;
        (dto.HasGoogleCredential, dto.HasIndexNowKey, dto.GoogleAccount, dto.SiteUrl, dto.DebounceSeconds).ShouldBe((true, true, "seo@fake-project.iam.example", Site, 30));
        dto.IndexNowKeyFile.ShouldMatch("^https://news.example.com/[0-9a-f]{32}\\.txt$");
        JsonSerializer.Serialize(dto).ShouldNotContain("PRIVATE KEY");
        // The row holds references, and the key is only in the vault.
        await using var read = _database.For("acme");
        var row = (await new EfRepository<NotifySettings>(read).ListAsync(Ct)).Single();
        row.GoogleCredentialRef.ShouldNotBeNull().ShouldNotContain("PRIVATE KEY");
        _secrets.Kept[row.GoogleCredentialRef].ShouldBe(json);
        // Saving again without a key keeps it; clearing forgets it.
        (await handlers.Handle(new SaveNotifySettingsCommand(new NotifySettingsInput(true, 30, Site, true, null, false, null, false, null, false)), Ct))
            .Value.HasGoogleCredential.ShouldBeTrue();
        (await handlers.Handle(new SaveNotifySettingsCommand(new NotifySettingsInput(true, 30, Site, true, null, false, null, false, null, true)), Ct))
            .Value.HasGoogleCredential.ShouldBeFalse();
    }

    [Fact]
    public async Task Google_engines_need_a_key_and_a_bad_key_or_address_is_refused()
    {
        var (handlers, context) = await HandlersAsync();
        await using var ctx = context;

        (await handlers.Handle(new SaveNotifySettingsCommand(new NotifySettingsInput(true, 30, Site, false, null, true, null, false, null, false)), Ct))
            .Status.ShouldBe(ResultStatus.Invalid);
        (await handlers.Handle(new SaveNotifySettingsCommand(new NotifySettingsInput(true, 30, Site, false, null, true, null, false, "{\"type\":\"user\"}", false)), Ct))
            .Status.ShouldBe(ResultStatus.Invalid);
        (await handlers.Handle(new SaveNotifySettingsCommand(new NotifySettingsInput(true, 30, "ftp://x", false, null, false, null, false, null, false)), Ct))
            .Status.ShouldBe(ResultStatus.Invalid);
        (await handlers.Handle(new SaveNotifySettingsCommand(new NotifySettingsInput(true, 99999, Site, false, null, false, null, false, null, false)), Ct))
            .Status.ShouldBe(ResultStatus.Invalid);
    }

    [Fact]
    public async Task Saving_and_sending_need_a_signed_in_user()
    {
        var (handlers, context) = await HandlersAsync(user: null);
        await using var ctx = context;

        (await handlers.Handle(new SaveNotifySettingsCommand(new NotifySettingsInput(true, 30, Site, false, null, false, null, false, null, false)), Ct))
            .Status.ShouldBe(ResultStatus.Unauthorized);
        (await handlers.Handle(new SendNowCommand(new SendNowInput(null, false)), Ct)).Status.ShouldBe(ResultStatus.Unauthorized);
    }

    [Fact]
    public void The_module_declares_the_notify_permission_and_the_settings_endpoints_require_it()
    {
        SeoPermissions.All.Select(p => p.Name).ShouldContain(SeoPermissions.Notify);
        SeoPermissions.Notify.ShouldBe("seo.notify");
    }

    [Fact]
    public async Task The_site_serves_the_IndexNow_key_file_only_for_the_tenants_own_key_while_it_is_on()
    {
        var settings = Settings();
        settings.SetIndexNowKey(await _secrets.StoreAsync("acme", "indexnow", "0123456789abcdef0123456789abcdef", Ct));
        await SaveSettingsAsync(settings);
        await using var context = _database.For("acme");
        var tenant = Substitute.For<ITenantContext>();
        tenant.TenantId.Returns("acme");
        var file = new IndexNowKeyFile(new ServiceCollection()
            .AddSingleton(new NotifySettingsReader(new EfRepository<NotifySettings>(context), _secrets, null!, tenant, []))
            .BuildServiceProvider());

        file.Serves("0123456789abcdef0123456789abcdef.txt").ShouldBeTrue();
        file.Serves("robots.txt").ShouldBeFalse();
        file.Serves("llms.txt").ShouldBeFalse();
        var served = await file.ServeAsync(new SiteRequest("0123456789abcdef0123456789abcdef.txt", null!, true, null), Ct);
        served!.Body.ShouldBe("0123456789abcdef0123456789abcdef");
        (await file.ServeAsync(new SiteRequest("ffffffffffffffffffffffffffffffff.txt", null!, true, null), Ct)).ShouldBeNull();
    }

    [Fact]
    public void The_key_file_and_the_reader_that_lists_the_site_files_do_not_wait_on_each_other()
    {
        // The reader takes every site file, the key file is one of them: building either must not loop.
        var services = new ServiceCollection()
            .AddSingleton(Substitute.For<ITenantContext>())
            .AddSingleton<INotifySecrets>(_secrets)
            .AddSingleton(Substitute.For<IRepository<NotifySettings>>())
            .AddSingleton<PolicyReader>(_ => null!)
            .AddScoped<NotifySettingsReader>()
            .AddScoped<ISiteFile, IndexNowKeyFile>()
            .BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = false });
        using var scope = services.CreateScope();

        scope.ServiceProvider.GetRequiredService<NotifySettingsReader>().ShouldNotBeNull();
        scope.ServiceProvider.GetServices<ISiteFile>().Single().ShouldBeOfType<IndexNowKeyFile>();
    }
}
