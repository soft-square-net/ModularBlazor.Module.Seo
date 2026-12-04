using soft.square.net.WebApi.Modules.Seo.Core.PolicyAggregate;
using soft.square.net.WebApi.Modules.Seo.UseCases.Policy;

namespace soft.square.net.WebApi.Modules.Seo.Web.Policy;

/// <summary>
/// PUT /policy: save the policy as its next version. <c>basedOn</c> is the version the editor opened (409 if someone
/// saved since); 400 lists every problem. Needs <c>seo.policy</c>.
/// </summary>
public sealed class Save : IEndpoint
{
    /// <summary>
    /// The request body: the whole policy (rules, profiles and keyword link settings), the version it was based on, and
    /// an optional comment. Without <c>linking</c> the current version's keyword link settings are kept; so are its site
    /// settings without <c>site</c>, and its AMP and primary host without <c>publication</c>.
    /// </summary>
    public sealed record PolicySave(int BasedOn, IReadOnlyList<RuleSetting> Rules, IReadOnlyDictionary<string, PublicationProfile>? Profiles, string? Comment,
        LinkingSettings? Linking = null, SiteSettings? Site = null, PublicationSettings? Publication = null);

    public static RouteHandlerBuilder Map(IEndpointRouteBuilder policy) =>
        policy.MapPut("/", HandleAsync)
            .RequirePermission(SeoPermissions.Policy)
            .WithName("Seo_SavePolicy")
            .WithSummary("Save the SEO policy as its next version.");

    private static async Task<Results<Ok<PolicyDto>, ProblemHttpResult>> HandleAsync(PolicySave save, ISender sender, CancellationToken ct) =>
        (await sender.Send(new SavePolicyCommand(save.BasedOn,
            new PolicyDocument(save.Rules ?? [], save.Profiles ?? new Dictionary<string, PublicationProfile>(), save.Linking, save.Site,
                save.Publication), save.Comment), ct)).ToOkResult();
}
