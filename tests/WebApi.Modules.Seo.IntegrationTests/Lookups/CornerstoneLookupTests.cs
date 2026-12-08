using System.Globalization;
using soft.square.net.WebApi.Modules.Seo.Core.LinkGraph;
using soft.square.net.WebApi.Modules.Seo.Infrastructure.Data;
using soft.square.net.WebApi.Modules.Seo.IntegrationTests.Data;
using soft.square.net.WebApi.Modules.Seo.UseCases;
using soft.square.net.WebApi.Modules.Seo.Web.Lookups;

namespace soft.square.net.WebApi.Modules.Seo.IntegrationTests.Lookups;

/// <summary><c>seo.cornerstones</c>: its declaration, and its source on a real database in English and Arabic.</summary>
public sealed class CornerstoneLookupTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);
    private readonly SeoDatabase _database = new();
    private readonly RecordingLookupBuilder _lookups = new();
    private readonly CultureInfo _culture = CultureInfo.CurrentUICulture;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public CornerstoneLookupTests() => new SeoLookups().Register(_lookups);

    public void Dispose()
    {
        CultureInfo.CurrentUICulture = _culture;
        _database.Dispose();
    }

    private RecordingLookupBuilder.Recorded<CornerstoneRow> Lookup => _lookups.Get<CornerstoneRow>(SeoLookups.Cornerstones);

    /// <summary>A published post with an English and an Arabic page.</summary>
    private async Task PublishAsync(int id, string title, string arabic, string tenant = "acme")
    {
        await using var db = _database.For(tenant);
        var post = new IndexedPost(id, $"p{id}");
        post.Update(1, "post.news", title, "local", Now.AddDays(-id), Now, false, Now);
        db.IndexedPosts.Add(post);
        db.IndexedPages.Add(new IndexedPage(id, "en", $"/news/post-{id}", title));
        db.IndexedPages.Add(new IndexedPage(id, "ar", $"/news/post-{id}-ar", arabic));
        await db.SaveChangesAsync(Ct);
    }

    private async Task MarkAsync(int id, string source = Cornerstone.FromEditor, string tenant = "acme")
    {
        await using var db = _database.For(tenant);
        db.Cornerstones.Add(new Cornerstone(id, source, "u-1", Now));
        await db.SaveChangesAsync(Ct);
    }

    /// <summary>Posts 1 and 2 are published cornerstones, 3 is published but not one, 4 is a cornerstone not published now.</summary>
    private async Task SeedAsync()
    {
        await PublishAsync(1, "Cairo metro guide", "دليل مترو القاهرة");
        await PublishAsync(2, "Alexandria beaches", "شواطئ الإسكندرية");
        await PublishAsync(3, "Weather today", "طقس اليوم");
        await MarkAsync(1);
        await MarkAsync(2, Cornerstone.FromPost);
        await MarkAsync(4);
        await PublishAsync(9, "Elsewhere", "في مكان آخر", tenant: "globex");
        await MarkAsync(9, tenant: "globex");
    }

    [Fact]
    public void DeclaresItBehindTheCornerstonesPermissionKeyedByPostId()
    {
        Lookup.PermissionName.ShouldBe(SeoPermissions.Cornerstones);
        SeoPermissions.All.ShouldContain(p => p.Name == SeoPermissions.Cornerstones);
        Lookup.SourceFactory.ShouldNotBeNull();
        Lookup.KeyExpression!.Body.ToString().ShouldBe("r.PostId");
        Lookup.TextExpression!.Body.ToString().ShouldBe("r.Title");
        Lookup.SearchFields.ShouldBe([nameof(CornerstoneRow.Title), nameof(CornerstoneRow.PublicId)]);
        Lookup.ColumnFields.ShouldBe([nameof(CornerstoneRow.Path), nameof(CornerstoneRow.Source), nameof(CornerstoneRow.Published)]);
        Lookup.Filters.Select(f => f.Property).ShouldBe([nameof(CornerstoneRow.Published)]);
    }

    [Fact]
    public async Task ListsTheTenantsCornerstonesWithTheirEnglishPages()
    {
        await SeedAsync();
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");

        await using var context = _database.For("acme");
        var rows = Lookup.Search(new Services(context));
        rows.Select(r => (r.PostId, r.Title, r.Path, r.Source, r.Published)).ShouldBe(
        [
            (4, "#4", "", Cornerstone.FromEditor, false),
            (2, "Alexandria beaches", "/news/post-2", Cornerstone.FromPost, true),
            (1, "Cairo metro guide", "/news/post-1", Cornerstone.FromEditor, true),
        ]);
        rows.Single(r => r.PostId == 1).PublicId.ShouldBe("p1");
    }

    [Fact]
    public async Task UsesTheArabicPagesForArabic()
    {
        await SeedAsync();
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ar-EG");

        await using var context = _database.For("acme");
        var services = new Services(context);
        Lookup.Search(services, "القاهرة").Select(r => (r.Title, r.Path)).ShouldBe([("دليل مترو القاهرة", "/news/post-1-ar")]);
        Lookup.Resolve(services, "2").Single().Title.ShouldBe("شواطئ الإسكندرية");
    }

    [Fact]
    public async Task SearchesFiltersAndResolvesSavedIds()
    {
        await SeedAsync();
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");

        await using var context = _database.For("acme");
        var services = new Services(context);
        Lookup.Search(services, "metro").Select(r => r.PostId).ShouldBe([1]);
        Lookup.Search(services, "p2").Select(r => r.PostId).ShouldBe([2]);
        Lookup.Search(services, filters: (nameof(CornerstoneRow.Published), true)).Select(r => r.PostId).ShouldBe([2, 1]);
        Lookup.Search(services, take: 1).Select(r => r.PostId).ShouldBe([4]);
        // A saved id resolves while its post is unpublished; a post that is not a cornerstone, or another tenant's, does not.
        Lookup.Resolve(services, "4", "3", "9").Select(r => r.Title).ShouldBe(["#4"]);
    }

    private sealed class Services(SeoDbContext context) : IServiceProvider
    {
        public object? GetService(Type serviceType) => serviceType == typeof(SeoDbContext) ? context : null;
    }
}
