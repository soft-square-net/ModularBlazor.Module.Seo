using Carter;
using Checks = soft.square.net.WebApi.Modules.Seo.Web.Checks;
using Links = soft.square.net.WebApi.Modules.Seo.Web.Links;
using Policy = soft.square.net.WebApi.Modules.Seo.Web.Policy;
using Notify = soft.square.net.WebApi.Modules.Seo.Web.Notify;
using Redirects = soft.square.net.WebApi.Modules.Seo.Web.Redirects;
using Rules = soft.square.net.WebApi.Modules.Seo.Web.Rules;
using Site = soft.square.net.WebApi.Modules.Seo.Web.Site;
using Suggestions = soft.square.net.WebApi.Modules.Seo.Web.Suggestions;

namespace soft.square.net.WebApi.Modules.Seo.Web;

/// <summary>
/// The module's route table, and its only Carter module (the runtime maps the Carter modules of the entry assembly,
/// under <c>/api/seo</c>). Every endpoint is listed here once, in the order of the OpenAPI document. A new endpoint:
/// add its file under the resource folder, then one line here.
/// </summary>
public sealed class SeoRoutes : ICarterModule
{
    public void AddRoutes(IEndpointRouteBuilder app)
    {
        // Problem details for domain rules and lost races, on the module's own groups (module code, unloads with it).
        var policy = app.MapGroup("/policy").WithTags("Policy").AddEndpointFilter<SeoProblemsFilter>();
        Policy.Get.Map(policy);
        Policy.Save.Map(policy);
        Policy.Starter.Map(policy);
        Policy.Resolve.Map(policy);
        Policy.ListVersions.Map(policy);
        Policy.GetVersion.Map(policy);

        // Telling search engines when a post changes (IndexNow, Google's Search Console): settings, the log, send now.
        var notify = app.MapGroup("/notify").WithTags("Notify").AddEndpointFilter<SeoProblemsFilter>();
        Notify.GetNotifySettings.Map(notify);
        Notify.SaveNotifySettings.Map(notify);
        Notify.ListNotifyLog.Map(notify);
        Notify.SendNotifyNow.Map(notify);

        var rules = app.MapGroup("/rules").WithTags("Rules").AddEndpointFilter<SeoProblemsFilter>();
        Rules.List.Map(rules);

        var check = app.MapGroup("/check").WithTags("Checks").AddEndpointFilter<SeoProblemsFilter>();
        Checks.Check.Map(check);

        // Wave 6c: the link graph, related posts (anonymous: seo.related on public pages) and cornerstones.
        var links = app.MapGroup("/links").WithTags("Links").AddEndpointFilter<SeoProblemsFilter>();
        Links.SuggestLinks.Map(links); // before /{postId:int}, for the reader of this table (the routes do not clash)
        Links.GetPostLinks.Map(links);

        var related = app.MapGroup("/related").WithTags("Links").AddEndpointFilter<SeoProblemsFilter>();
        Links.GetRelated.Map(related);

        var cornerstones = app.MapGroup("/cornerstones").WithTags("Cornerstones").AddEndpointFilter<SeoProblemsFilter>();
        Links.ListCornerstones.Map(cornerstones);
        Links.MarkCornerstone.Map(cornerstones);
        Links.UnmarkCornerstone.Map(cornerstones);

        // Wave 7b: keyword suggestions (merged from every IKeywordSuggester), dismissals, and the orphan report.
        var suggestions = app.MapGroup("/suggestions").WithTags("Suggestions").AddEndpointFilter<SeoProblemsFilter>();
        Suggestions.Get.Map(suggestions);
        Suggestions.Ask.Map(suggestions);
        Suggestions.Dismiss.Map(suggestions);
        Suggestions.Restore.Map(suggestions);

        var reports = app.MapGroup("/reports").WithTags("Reports").AddEndpointFilter<SeoProblemsFilter>();
        Links.Orphans.Map(reports);

        // Phase 3: the manual redirects (seo.policy), and the public answers Site reads and forwards (anonymous; the
        // tenant from the host name or X-Tenant). The JSON answers before the catch-all of the crawl files.
        var redirects = app.MapGroup("/redirects").WithTags("Redirects").AddEndpointFilter<SeoProblemsFilter>();
        Redirects.ListRedirects.Map(redirects);
        Redirects.AddRedirect.Map(redirects);
        Redirects.ChangeRedirect.Map(redirects);
        Redirects.RemoveRedirect.Map(redirects);

        var site = app.MapGroup("/site").WithTags("Site").AddEndpointFilter<SeoProblemsFilter>();
        Site.GetSiteSettings.Map(site);
        Site.GetSiteRedirects.Map(site);
        Site.GetSiteHead.Map(site);
        Site.GetSiteProfile.Map(site);
        Site.GetSiteFile.Map(site);
    }
}
