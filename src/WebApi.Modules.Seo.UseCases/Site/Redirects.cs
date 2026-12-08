using soft.square.net.WebApi.Modules.Seo.Core;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Modules.Seo.Core.Site;

namespace soft.square.net.WebApi.Modules.Seo.UseCases.Site;

/// <summary>A manual redirect as the Redirects page shows it.</summary>
/// <param name="Id">Its id, for changing or removing it.</param>
/// <param name="From">The old address (a path on the site, with its query when it has one).</param>
/// <param name="To">Where it goes (a path on the site or an http(s) address); null for 410.</param>
/// <param name="Status">301, 302 or 410.</param>
public sealed record RedirectDto(int Id, string From, string? To, int Status, string? Note, string UpdatedBy, DateTimeOffset UpdatedAt)
{
    public static RedirectDto Of(Redirect r) => new(r.Id, r.From, r.To, r.Status, r.Note, r.UpdatedBy, r.UpdatedAt);
}

/// <summary>A page of redirects, by old address.</summary>
public sealed record RedirectPage(IReadOnlyList<RedirectDto> Items, int Page, int PageSize, int Total);

/// <summary>What an editor sends to add or change a redirect.</summary>
/// <param name="From">The old address: a path on the site (<c>/old-section</c>, <c>/article.php?id=5</c>) or a full address on it.</param>
/// <param name="To">Where it goes: a path on the site or an http(s) address; leave it out for 410.</param>
/// <param name="Status">301 (moved for good, the usual), 302 (for now) or 410 (gone).</param>
/// <param name="Note">Why it is there (optional).</param>
public sealed record RedirectInput(string From, string? To, int Status, string? Note);

/// <summary><c>GET /redirects?search=&amp;page=&amp;pageSize=</c>: the tenant's redirects, by old address.</summary>
public sealed record ListRedirectsQuery(string? Search, int Page = 1, int PageSize = 50) : IQuery<Result<RedirectPage>>;

/// <summary><c>POST /redirects</c>: adds one (needs <c>seo.policy</c>).</summary>
public sealed record AddRedirectCommand(RedirectInput Redirect) : ICommand<Result<RedirectDto>>;

/// <summary><c>PUT /redirects/{id}</c>: changes one, its old address included (needs <c>seo.policy</c>).</summary>
public sealed record ChangeRedirectCommand(int Id, RedirectInput Redirect) : ICommand<Result<RedirectDto>>;

/// <summary><c>DELETE /redirects/{id}</c>: removes one (needs <c>seo.policy</c>).</summary>
public sealed record RemoveRedirectCommand(int Id) : ICommand<Result>;

/// <summary>
/// The Redirects page's use cases. An old address has one redirect. Chains are refused, so every redirect is one hop
/// (search engines follow few, and each loses time): a redirect may not go to an old address that itself redirects, and
/// an old address may not be one other redirects go to; the message names the redirect to change instead. A tenant has at
/// most <see cref="SeoOptions.MaxRedirects"/>.
/// </summary>
public sealed class RedirectHandlers(IRepository<Redirect> redirects, IAccessScopes access, IOptions<SeoOptions> options, TimeProvider clock) :
    IQueryHandler<ListRedirectsQuery, Result<RedirectPage>>,
    ICommandHandler<AddRedirectCommand, Result<RedirectDto>>,
    ICommandHandler<ChangeRedirectCommand, Result<RedirectDto>>,
    ICommandHandler<RemoveRedirectCommand, Result>
{
    public async ValueTask<Result<RedirectPage>> Handle(ListRedirectsQuery query, CancellationToken ct)
    {
        var max = options.Value.MaxPageSize;
        if (query.Page < 1 || query.PageSize < 1 || query.PageSize > max)
            return Result<RedirectPage>.Invalid(new ValidationError(Texts.T("page starts at 1, pageSize is between 1 and {0}.", max)));
        var total = await redirects.CountAsync(new RedirectsSpec(query.Search), ct);
        var items = await redirects.ListAsync(new RedirectsSpec(query.Search, (query.Page - 1) * query.PageSize, query.PageSize), ct);
        return new RedirectPage([.. items.Select(RedirectDto.Of)], query.Page, query.PageSize, total);
    }

    public async ValueTask<Result<RedirectDto>> Handle(AddRedirectCommand command, CancellationToken ct)
    {
        if (access.UserId is not { Length: > 0 } me) return Result<RedirectDto>.Unauthorized(Texts.T("Sign in first."));
        if (command.Redirect is not { } input) return Result<RedirectDto>.Invalid(new ValidationError(Texts.T("Send the redirect.")));
        if (await redirects.CountAsync(ct) >= options.Value.MaxRedirects)
            return Result<RedirectDto>.Invalid(new ValidationError(Texts.T("A site has at most {0} redirects; remove old ones first.", options.Value.MaxRedirects)));

        Redirect redirect;
        try { redirect = new Redirect(input.From, input.To, input.Status, input.Note, me, clock.GetUtcNow()); }
        catch (DomainException e) { return Result<RedirectDto>.Invalid(new ValidationError(e.Message)); }

        if (await redirects.FirstOrDefaultAsync(new RedirectFromSpec(redirect.From), ct) is not null)
            return Result<RedirectDto>.Conflict(Texts.T("'{0}' already redirects; change that redirect instead.", redirect.From));
        if (await ChainAsync(redirect, ct) is { } chain) return Result<RedirectDto>.Invalid(new ValidationError(chain));

        await redirects.AddAsync(redirect, ct);
        return RedirectDto.Of(redirect);
    }

    public async ValueTask<Result<RedirectDto>> Handle(ChangeRedirectCommand command, CancellationToken ct)
    {
        if (access.UserId is not { Length: > 0 } me) return Result<RedirectDto>.Unauthorized(Texts.T("Sign in first."));
        if (command.Redirect is not { } input) return Result<RedirectDto>.Invalid(new ValidationError(Texts.T("Send the redirect.")));
        var redirect = await redirects.GetByIdAsync(command.Id, ct);
        if (redirect is null) return Result<RedirectDto>.NotFound(Texts.T("There is no redirect {0}.", command.Id));

        string from;
        try
        {
            from = RedirectPaths.From(input.From);
            if (from != redirect.From)
            {
                // A new old address: a new redirect in its place (the old address no longer redirects).
                if (await redirects.FirstOrDefaultAsync(new RedirectFromSpec(from), ct) is not null)
                    return Result<RedirectDto>.Conflict(Texts.T("'{0}' already redirects; change that redirect instead.", from));
                var moved = new Redirect(from, input.To, input.Status, input.Note, me, clock.GetUtcNow());
                if (await ChainAsync(moved, ct, redirect.Id) is { } movedChain) return Result<RedirectDto>.Invalid(new ValidationError(movedChain));
                await redirects.DeleteAsync(redirect, ct);
                await redirects.AddAsync(moved, ct);
                return RedirectDto.Of(moved);
            }
            redirect.Change(input.To, input.Status, input.Note, me, clock.GetUtcNow());
        }
        catch (DomainException e) { return Result<RedirectDto>.Invalid(new ValidationError(e.Message)); }

        if (await ChainAsync(redirect, ct, redirect.Id) is { } chain) return Result<RedirectDto>.Invalid(new ValidationError(chain));
        await redirects.UpdateAsync(redirect, ct);
        return RedirectDto.Of(redirect);
    }

    public async ValueTask<Result> Handle(RemoveRedirectCommand command, CancellationToken ct)
    {
        if (access.UserId is not { Length: > 0 }) return Result.Unauthorized(Texts.T("Sign in first."));
        var redirect = await redirects.GetByIdAsync(command.Id, ct);
        if (redirect is null) return Result.NotFound(Texts.T("There is no redirect {0}.", command.Id));
        await redirects.DeleteAsync(redirect, ct);
        return Result.NoContent();
    }

    /// <summary>Why <paramref name="redirect"/> would make a chain of two redirects, or null.</summary>
    private async Task<string?> ChainAsync(Redirect redirect, CancellationToken ct, int? self = null)
    {
        if (RedirectPaths.SitePath(redirect.To) is { } target
            && await redirects.FirstOrDefaultAsync(new RedirectFromSpec(target), ct) is { } next && next.Id != self)
            return next.To is null
                ? Texts.T("'{0}' is gone (410); a redirect can not go there.", target)
                : Texts.T("'{0}' itself redirects to '{1}'; send '{2}' straight there.", target, next.To, redirect.From);

        var into = (await redirects.ListAsync(new RedirectsToSpec(redirect.From), ct)).FirstOrDefault(r => r.Id != self);
        return into is null
            ? null
            : Texts.T("'{0}' redirects to '{1}'; change it to go where '{2}' goes, then add this one.", into.From, redirect.From, redirect.From);
    }
}
