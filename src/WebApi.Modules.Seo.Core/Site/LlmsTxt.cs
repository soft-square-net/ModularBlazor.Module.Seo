using System.Text;

namespace soft.square.net.WebApi.Modules.Seo.Core.Site;

/// <summary>A link of <c>llms.txt</c>: its text, its address and what it is about.</summary>
public sealed record LlmsLink(string Title, string Url, string? Note = null);

/// <summary>One language's part of <c>llms.txt</c>: its home page, its sections and its recent important posts.</summary>
public sealed record LlmsLanguage(string Language, string? Name, string Home, string? Description, IReadOnlyList<LlmsLink> Sections,
    IReadOnlyList<LlmsLink> Posts, IReadOnlyList<LlmsLink> Feeds);

/// <summary>
/// <c>/llms.txt</c> (site-and-crawl.md, "Robots and AI crawlers"; the format of llmstxt.org): the publication's name as the
/// <c>#</c> heading, its description as the <c>&gt;</c> quote, then per language its sections and its recent important
/// posts (cornerstones) as Markdown link lists, and the sitemap and feeds under <c>## Optional</c>.
/// </summary>
public static class LlmsTxt
{
    public static string Build(string name, string? description, string? alternateName, IReadOnlyList<LlmsLanguage> languages, string? sitemap)
    {
        var text = new StringBuilder();
        text.Append("# ").Append(Line(name)).Append("\n\n");
        if (Line(description) is { Length: > 0 } summary) text.Append("> ").Append(summary).Append("\n\n");
        if (Line(alternateName) is { Length: > 0 } alternate) text.Append("Also known as ").Append(alternate).Append(".\n\n");
        if (languages.Count > 1)
        {
            text.Append("Languages:\n\n");
            foreach (var l in languages) text.Append("- [").Append(Line(l.Name) is { Length: > 0 } n ? $"{n} ({l.Language})" : l.Language)
                .Append("](").Append(l.Home).Append(")\n");
            text.Append('\n');
        }

        var several = languages.Count > 1;
        foreach (var l in languages)
        {
            Section(text, several ? $"Sections ({l.Language})" : "Sections", l.Sections);
            Section(text, several ? $"Important posts ({l.Language})" : "Important posts", l.Posts);
        }

        var optional = new List<LlmsLink>();
        if (sitemap is not null) optional.Add(new LlmsLink("Sitemap", sitemap));
        optional.AddRange(languages.SelectMany(l => l.Feeds));
        Section(text, "Optional", optional);
        return text.ToString().TrimEnd('\n') + "\n";
    }

    private static void Section(StringBuilder text, string heading, IReadOnlyList<LlmsLink> links)
    {
        if (links.Count == 0) return;
        text.Append("## ").Append(heading).Append("\n\n");
        foreach (var link in links)
        {
            text.Append("- [").Append(Label(link.Title)).Append("](").Append(link.Url).Append(')');
            if (Line(link.Note) is { Length: > 0 } note) text.Append(": ").Append(note);
            text.Append('\n');
        }
        text.Append('\n');
    }

    /// <summary>Text on one line: line breaks and runs of spaces become one space.</summary>
    private static string? Line(string? text) =>
        text is null ? null : string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>A link's text with the brackets that would end it escaped.</summary>
    private static string Label(string text) => (Line(text) ?? "").Replace("[", "\\[", StringComparison.Ordinal).Replace("]", "\\]", StringComparison.Ordinal);
}
