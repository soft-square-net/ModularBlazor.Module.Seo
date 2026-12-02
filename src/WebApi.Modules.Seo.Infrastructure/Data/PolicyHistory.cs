using Microsoft.EntityFrameworkCore;
using soft.square.net.WebApi.Modules.Seo.UseCases.Policy;

namespace soft.square.net.WebApi.Modules.Seo.Infrastructure.Data;

/// <summary>
/// <see cref="IPolicyHistory"/> over <c>policy_versions</c>: a list reads only the summary columns, never the
/// documents. The tenant filter is the DbContext's.
/// </summary>
public sealed class PolicyHistory(SeoDbContext db) : IPolicyHistory
{
    public async Task<PolicyVersionPage> ListAsync(int page, int pageSize, CancellationToken ct)
    {
        var versions = db.PolicyVersions.AsNoTracking();
        var total = await versions.CountAsync(ct);
        var items = await versions.OrderByDescending(v => v.Number)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(v => new PolicyVersionSummary(v.Number, v.SavedBy, v.SavedAt, v.Comment))
            .ToListAsync(ct);
        return new PolicyVersionPage(items, page, pageSize, total);
    }

    public async Task<PolicySnapshot?> GetAsync(int version, CancellationToken ct)
    {
        var found = await db.PolicyVersions.AsNoTracking().FirstOrDefaultAsync(v => v.Number == version, ct);
        return found is null ? null : new PolicySnapshot(found.Number, false, found.SavedBy, found.SavedAt, found.Comment, found.Read());
    }

    public Task<bool> HasVersionAsync(string savedBy, string comment, CancellationToken ct) =>
        db.PolicyVersions.AsNoTracking().AnyAsync(v => v.SavedBy == savedBy && v.Comment == comment, ct);
}
