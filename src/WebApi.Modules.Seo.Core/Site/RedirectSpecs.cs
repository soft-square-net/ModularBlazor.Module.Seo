namespace soft.square.net.WebApi.Modules.Seo.Core.Site;

/// <summary>The tenant's redirects (the tenant filter is the DbContext's), by old address, optionally those whose addresses contain <c>search</c>.</summary>
public sealed class RedirectsSpec : Specification<Redirect>
{
    public RedirectsSpec(string? search = null, int? skip = null, int? take = null)
    {
        if (!string.IsNullOrWhiteSpace(search))
        {
            var text = search.Trim();
            Query.Where(r => r.From.Contains(text) || (r.To != null && r.To.Contains(text)));
        }
        Query.OrderBy(r => r.From);
        if (skip is { } s) Query.Skip(s);
        if (take is { } t) Query.Take(t);
    }
}

/// <summary>The redirect from one old address.</summary>
public sealed class RedirectFromSpec : SingleResultSpecification<Redirect>
{
    public RedirectFromSpec(string from) => Query.Where(r => r.From == from);
}

/// <summary>The redirects to one new address (a path on the site), for chains.</summary>
public sealed class RedirectsToSpec : Specification<Redirect>
{
    public RedirectsToSpec(string to) => Query.Where(r => r.To == to).OrderBy(r => r.From);
}
