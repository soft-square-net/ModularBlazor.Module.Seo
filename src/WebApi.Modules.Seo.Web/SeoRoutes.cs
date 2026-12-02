using Carter;
using Checks = soft.square.net.WebApi.Modules.Seo.Web.Checks;
using Links = soft.square.net.WebApi.Modules.Seo.Web.Links;
using Policy = soft.square.net.WebApi.Modules.Seo.Web.Policy;
using Rules = soft.square.net.WebApi.Modules.Seo.Web.Rules;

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

        var rules = app.MapGroup("/rules").WithTags("Rules").AddEndpointFilter<SeoProblemsFilter>();
        Rules.List.Map(rules);

        var check = app.MapGroup("/check").WithTags("Checks").AddEndpointFilter<SeoProblemsFilter>();
        Checks.Check.Map(check);

        // Wave 6c: the link graph, related posts (anonymous: seo.related on public pages) and cornerstones.
        var links = app.MapGroup("/links").WithTags("Links").AddEndpointFilter<SeoProblemsFilter>();
        Links.GetPostLinks.Map(links);

        var related = app.MapGroup("/related").WithTags("Links").AddEndpointFilter<SeoProblemsFilter>();
        Links.GetRelated.Map(related);

        var cornerstones = app.MapGroup("/cornerstones").WithTags("Cornerstones").AddEndpointFilter<SeoProblemsFilter>();
        Links.ListCornerstones.Map(cornerstones);
        Links.MarkCornerstone.Map(cornerstones);
        Links.UnmarkCornerstone.Map(cornerstones);
    }
}
