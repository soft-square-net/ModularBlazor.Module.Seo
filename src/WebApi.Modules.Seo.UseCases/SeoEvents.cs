using soft.square.net.Content.Contracts;

namespace soft.square.net.WebApi.Modules.Seo.UseCases;

/// <summary>
/// The module's integration events, in one place. Event types are <c>seo.&lt;event&gt;.v&lt;n&gt;</c>; never change a
/// published version's data: add a <c>v2</c> next to it. Other modules subscribe with their own copy of the data record.
/// The module follows Content's publication events for the link graph (wave 6c, <see cref="Links.PostIndexer"/>).
/// </summary>
public static class SeoEvents
{
    /// <summary>
    /// A new version of the tenant's policy was saved, in the same save as the change. Renderers and Module.Readers
    /// refresh what they keep of it (the publication profile, the rules' levels); stored checks of older versions stay
    /// as they were.
    /// </summary>
    public const string PolicyChanged = "seo.policy-changed.v1";

    /// <summary>What a policy event is about: the tenant's one policy.</summary>
    public const string PolicySubject = "policy";

    /// <summary>
    /// The patterns of the events this module handles (the manifest's <c>Subscriptions</c>): a post published, updated or
    /// taken down keeps the link graph, the index of published posts and the cornerstones up to date.
    /// </summary>
    public static IReadOnlyList<string> Subscriptions { get; } =
        [ContentEventTypes.PostPublished, ContentEventTypes.PostUpdated, ContentEventTypes.PostUnpublished];
}

/// <summary>The data of <see cref="SeoEvents.PolicyChanged"/>.</summary>
/// <param name="Version">The new version's number.</param>
/// <param name="ChangedBy">Who saved it (a user id).</param>
/// <param name="At">When.</param>
/// <param name="Languages">The languages the publication profile has in this version.</param>
public sealed record PolicyChanged(int Version, string ChangedBy, DateTimeOffset At, IReadOnlyList<string> Languages);
