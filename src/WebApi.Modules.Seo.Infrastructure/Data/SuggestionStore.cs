using Microsoft.EntityFrameworkCore;
using soft.square.net.WebApi.Modules.Seo.Core.Suggestions;
using soft.square.net.WebApi.Modules.Seo.UseCases.Suggestions;

namespace soft.square.net.WebApi.Modules.Seo.Infrastructure.Data;

/// <summary>The stored keyword suggestions and the dismissals over <see cref="SeoDbContext"/> (the tenant filter is the context's).</summary>
public sealed class SuggestionStore(SeoDbContext db) : ISuggestionStore
{
    public Task<StoredSuggestions?> StoredAsync(int postId, string culture, string language, CancellationToken ct)
    {
        var c = culture.Trim().ToLowerInvariant();
        var l = language.Trim().ToLowerInvariant();
        return db.Suggestions.FirstOrDefaultAsync(s => s.PostId == postId && s.Culture == c && s.Language == l, ct);
    }

    public void Add(StoredSuggestions stored) => db.Suggestions.Add(stored);

    public async Task<IReadOnlyList<DismissedSuggestion>> DismissedAsync(int postId, CancellationToken ct) =>
        await db.DismissedSuggestions.Where(d => d.PostId == postId).OrderBy(d => d.DismissedAt).ThenBy(d => d.Id).ToListAsync(ct);

    public void Add(DismissedSuggestion dismissed) => db.DismissedSuggestions.Add(dismissed);

    public void Remove(DismissedSuggestion dismissed) => db.DismissedSuggestions.Remove(dismissed);

    public Task SaveAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}
