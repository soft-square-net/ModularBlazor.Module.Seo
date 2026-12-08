using soft.square.net.WebApi.Modules.Seo.Core;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Modules.Seo.Core.PolicyAggregate.Specifications;
using soft.square.net.WebApi.Modules.Seo.UseCases.Rules;

namespace soft.square.net.WebApi.Modules.Seo.UseCases.Policy;

/// <summary>
/// Save the policy as its next version. <paramref name="BasedOn"/> is the version the editor opened (0 for the starter
/// policy); when someone saved since, the save is refused (409) so it cannot undo their change. A policy without
/// keyword link settings (<see cref="PolicyDocument.Linking"/> null: a client older than them, or the profile page)
/// keeps the current version's; so do one without site settings (<see cref="PolicyDocument.Site"/>: the profile page) and
/// one without AMP and the primary host (<see cref="PolicyDocument.Publication"/>: the policy and site pages).
/// </summary>
public sealed record SavePolicyCommand(int BasedOn, PolicyDocument Policy, string? Comment) : ICommand<Result<PolicyDto>>;

/// <summary>
/// Checks the policy (400 with every problem), saves it as the next version, and publishes
/// <see cref="SeoEvents.PolicyChanged"/> in the same save (the outbox row is written with the version).
/// </summary>
public sealed class SavePolicyHandler(IRepository<SeoPolicy> policies, IRuleCatalog catalog, IAccessScopes access,
    IIntegrationEvents events, TimeProvider clock) : ICommandHandler<SavePolicyCommand, Result<PolicyDto>>
{
    public async ValueTask<Result<PolicyDto>> Handle(SavePolicyCommand command, CancellationToken ct)
    {
        if (access.UserId is not { Length: > 0 } me) return Result<PolicyDto>.Unauthorized(Texts.T("Sign in first."));
        if (command.Policy is null) return Result<PolicyDto>.Invalid(new ValidationError(Texts.T("Send the policy.")));

        var (_, problems) = PolicyValidation.Normalize(command.Policy, catalog.Find);
        if (problems.Count > 0) return Result<PolicyDto>.Invalid([.. problems.Select(p => new ValidationError(p))]);
        if (PolicyText.Text(command.Comment) is { Length: > SeoPolicy.CommentMaxLength })
            return Result<PolicyDto>.Invalid(new ValidationError(Texts.T("The comment is at most {0} characters.", SeoPolicy.CommentMaxLength)));

        var now = clock.GetUtcNow();
        var policy = await policies.FirstOrDefaultAsync(new CurrentPolicySpec(), ct);
        var current = policy?.Version ?? 0;
        if (command.BasedOn != current)
            return Result<PolicyDto>.Conflict(
                $"The policy changed since you opened it (you had version {command.BasedOn}, it is now {current}). Reload it and make your change again.");

        // A part the save leaves out (an older client, or a page that edits another part) keeps the current version's.
        var stored = policy?.Read();
        var document = command.Policy with
        {
            Linking = command.Policy.Linking ?? stored?.Linking ?? LinkingSettings.Starter,
            Site = command.Policy.Site ?? stored?.Site ?? SiteSettings.Starter,
            Publication = command.Policy.Publication ?? stored?.Publication ?? PublicationSettings.Starter
        };

        PolicyVersion saved;
        if (policy is null)
        {
            policy = SeoPolicy.Create(document, catalog.Find, me, now, command.Comment);
            saved = policy.Versions.Single();
            Announce(saved, me, now);
            await policies.AddAsync(policy, ct);
        }
        else
        {
            saved = policy.Save(command.BasedOn, document, catalog.Find, me, now, command.Comment);
            Announce(saved, me, now);
            await policies.UpdateAsync(policy, ct);
        }

        return PolicyDto.From(new PolicySnapshot(saved.Number, false, saved.SavedBy, saved.SavedAt, saved.Comment, saved.Read()), catalog);
    }

    // Publish only adds a row to the module's outbox; it is written by the same save as the version, and sent once
    // that save commits (never when it fails, as when another save of the same version won the race).
    private void Announce(PolicyVersion saved, string me, DateTimeOffset now) =>
        events.Publish(SeoEvents.PolicyChanged,
            new PolicyChanged(saved.Number, me, now, [.. saved.Read().Profiles.Keys.Order(StringComparer.Ordinal)]),
            SeoEvents.PolicySubject);
}
