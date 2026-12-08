using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using soft.square.net.WebApi.Modules.Seo.Core;
using soft.square.net.WebApi.Modules.Seo.Core.PolicyAggregate;
using soft.square.net.WebApi.Modules.Seo.Core.Site;
using soft.square.net.WebApi.Modules.Seo.UseCases.Checks;
using soft.square.net.WebApi.Modules.Seo.UseCases.Site;

namespace soft.square.net.WebApi.Modules.Seo.UnitTests.Core;

/// <summary>
/// The server's error texts: every <c>Texts.T("…")</c> in the code (and every text a constant names) has its Arabic in
/// Core's i18n/ar.json, with the same placeholders, and is shown in the request's language.
/// </summary>
public sealed partial class TextsTests
{
    /// <summary>The texts passed to <see cref="Texts.T(string)"/> through a constant, which the scan of the code can't see.</summary>
    private static readonly string[] Named =
        [.. SeoCheckProblems.All, "DynamicFields gave no field {0} version {1} to render the post with.", GetSiteFileHandler.SiteListsDown];

    [Fact]
    public void Every_server_text_has_its_Arabic_with_the_same_placeholders()
    {
        var root = Root();
        var keys = Directory.EnumerateFiles(Path.Combine(root, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Split(Path.DirectorySeparatorChar).Any(part => part is "obj" or "bin"))
            .SelectMany(f => Call().Matches(File.ReadAllText(f)).Select(m => JsonSerializer.Deserialize<string>($"\"{m.Groups[1].Value}\"")!))
            .Concat(Named)
            .Distinct()
            .ToList();

        keys.Count.ShouldBeGreaterThan(100);
        var missing = keys.Where(k => !Texts.Arabic.ContainsKey(k)).ToList();
        missing.ShouldBeEmpty("no Arabic in WebApi.Modules.Seo.Core/i18n/ar.json for: " + string.Join(" | ", missing));
        foreach (var key in keys)
            Placeholders(Texts.Arabic[key]).ShouldBe(Placeholders(key), ignoreOrder: true, key);
    }

    [Fact]
    public void The_text_follows_the_UI_culture()
    {
        In("ar", () => Texts.T("Post {0} was not found.", 7)).ShouldBe("لم يُعثر على المنشور 7.");
        In("ar-EG", () => Texts.T("Post {0} was not found.", 7)).ShouldBe("لم يُعثر على المنشور 7.");
        In("en", () => Texts.T("Post {0} was not found.", 7)).ShouldBe("Post 7 was not found.");
        In("fr", () => Texts.T("Sign in first.")).ShouldBe("Sign in first.");
    }

    [Fact]
    public void A_broken_domain_rule_says_why_in_the_callers_language()
    {
        In("en", () => Should.Throw<DomainException>(() => RedirectPaths.From("/a b")).Message).ShouldBe("'/a b' holds a space; write it as %20.");
        In("ar", () => Should.Throw<DomainException>(() => RedirectPaths.From("/a b")).Message).ShouldBe("'/a b' يحوي مسافة؛ اكتبها %20.");
    }

    [Fact]
    public void Policy_problems_are_in_the_callers_language()
    {
        var policy = StarterPolicy.Create() with { Linking = new LinkingSettings(true, -1, null, null) };

        In("en", () => PolicyValidation.Normalize(policy, RuleCatalog.Find).Problems)
            .ShouldContain($"Keyword links: links per post is -1; it must be between 0 and {LinkingSettings.MaxLinksLimit}.");
        In("ar", () => PolicyValidation.Normalize(policy, RuleCatalog.Find).Problems)
            .ShouldContain($"روابط الكلمات المفتاحية: عدد الروابط لكل منشور -1؛ يجب أن يكون بين 0 و{LinkingSettings.MaxLinksLimit}.");
    }

    private static T In<T>(string culture, Func<T> run)
    {
        var (ui, current) = (CultureInfo.CurrentUICulture, CultureInfo.CurrentCulture);
        CultureInfo.CurrentUICulture = CultureInfo.CurrentCulture = new CultureInfo(culture);
        try { return run(); }
        finally { (CultureInfo.CurrentUICulture, CultureInfo.CurrentCulture) = (ui, current); }
    }

    private static IEnumerable<string> Placeholders(string text) => Placeholder().Matches(text).Select(m => m.Value).Distinct();

    private static string Root()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "global.json"))) directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("The repository root was not found.");
    }

    [GeneratedRegex("""Texts\.T\("((?:[^"\\]|\\.)*)"[,)]""")]
    private static partial Regex Call();

    [GeneratedRegex(@"\{\{|\}\}|\{[A-Za-z0-9]+(:[^}]*)?\}")]
    private static partial Regex Placeholder();
}
