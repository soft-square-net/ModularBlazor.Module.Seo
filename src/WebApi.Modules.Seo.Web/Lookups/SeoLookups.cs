using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using soft.square.net.WebApi.Contracts.Lookups;
using soft.square.net.WebApi.Modules.Seo.Infrastructure.Data;

namespace soft.square.net.WebApi.Modules.Seo.Web.Lookups;

/// <summary>
/// <c>seo.cornerstones</c>: the tenant's cornerstone posts (the main post about its concepts), for pickers that offer
/// or show them. Key = Content's post id (what <c>/cornerstones/{postId}</c> takes). Text = the post's page title in
/// the request's language (its Arabic page for <c>ar</c>), else its published title, else <c>#postId</c> for a
/// cornerstone whose post is not published now, so a saved id still resolves.
/// <para>Cornerstones are tenant editorial data, so the lookup needs <see cref="SeoPermissions.Cornerstones"/>, the
/// module's existing cornerstone permission. The tenant filter comes from <see cref="SeoDbContext"/>.</para>
/// </summary>
public sealed class SeoLookups : ILookupModule
{
    public const string Cornerstones = "cornerstones";

    public void Register(ILookupBuilder lookups) =>
        lookups.For<CornerstoneRow>(Cornerstones)
            .Label("SEO cornerstones", "The cornerstone posts: the main post about its concepts, which other posts about them should link to.")
            .Permission(SeoPermissions.Cornerstones)
            .Source(CornerstoneRow.Query)
            .Key(r => r.PostId)
            .Text(r => r.Title)
            .SearchOn(nameof(CornerstoneRow.Title), nameof(CornerstoneRow.PublicId))
            .OrderBy(r => r.Title)
            .FilterOn(nameof(CornerstoneRow.Published), "Published")
            .Columns(nameof(CornerstoneRow.Path), nameof(CornerstoneRow.Source), nameof(CornerstoneRow.Published));
}

/// <summary>One row of <c>seo.cornerstones</c>: a cornerstone and what the link graph knows of its post.</summary>
public sealed class CornerstoneRow
{
    public int PostId { get; set; }

    /// <summary>The page title in the request's language, else the post's title, else <c>#postId</c>.</summary>
    public string Title { get; set; } = "";

    /// <summary>The post's public id; empty while it is not published.</summary>
    public string PublicId { get; set; } = "";

    /// <summary>The page's path in the request's language, else any of its pages; empty while it is not published.</summary>
    public string Path { get; set; } = "";

    /// <summary><c>editor</c> (marked in Seo) or <c>post</c> (the post's own <c>cornerstone</c> value).</summary>
    public string Source { get; set; } = "";

    /// <summary>Whether the post is published now (it is in the link graph).</summary>
    public bool Published { get; set; }

    public static IQueryable<CornerstoneRow> Query(IServiceProvider services)
    {
        var db = services.GetRequiredService<SeoDbContext>();
        var lang = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.ToLowerInvariant();
        var prefix = lang + "-";
        return from c in db.Cornerstones
               join p in db.IndexedPosts on c.PostId equals p.PostId into posts
               from p in posts.DefaultIfEmpty()
               let page = db.IndexedPages
                   .Where(g => g.PostId == c.PostId && (g.Culture == lang || g.Culture.StartsWith(prefix)))
                   .OrderBy(g => g.Culture)
                   .FirstOrDefault()
               let anyPath = db.IndexedPages.Where(g => g.PostId == c.PostId).OrderBy(g => g.Culture).Select(g => g.Path).FirstOrDefault()
               select new CornerstoneRow
               {
                   PostId = c.PostId,
                   Title = page != null && page.Title != "" ? page.Title
                       : p != null && p.Title != "" ? p.Title
                       : "#" + c.PostId.ToString(),
                   PublicId = p != null ? p.PublicId : "",
                   Path = page != null ? page.Path : anyPath ?? "",
                   Source = c.Source,
                   Published = p != null,
               };
    }
}
