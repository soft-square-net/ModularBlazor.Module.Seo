using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using soft.square.net.ModularBlazor.Abstractions;
using soft.square.net.ModularBlazor.Abstractions.Shell;
using soft.square.net.Module.Seo.Model;
using soft.square.net.Module.Seo.Panel;
using Core = soft.square.net.WebApi.Modules.Seo.Core.PolicyAggregate;

namespace soft.square.net.Module.Seo.Tests;

/// <summary>
/// Arabic and English: every text the module shows has an Arabic entry (the keys are the English texts, so English
/// needs no file), and the file ships inside the module. RTL and the theme: the stylesheet uses logical sides only and
/// theme tokens for colours.
/// </summary>
public partial class TextsAndStylesTests
{
    private static readonly string ModuleDir = Path.Combine(RepoRoot(), "src", "Module.Seo");

    internal static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "ModularBlazor.Module.Seo.slnx"))) return dir.FullName;
        throw new InvalidOperationException("The repository root (ModularBlazor.Module.Seo.slnx) was not found.");
    }

    private static IEnumerable<string> Sources(string pattern) =>
        Directory.EnumerateFiles(ModuleDir, pattern, SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                        && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"));

    private static Dictionary<string, string> Arabic() =>
        JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(ModuleDir, "i18n", "ar.json")))!;

    /// <summary>L["..."] in the sources, plus the texts looked up by value: Texts, and the rule catalog's English texts.</summary>
    private static IReadOnlyList<string> Keys()
    {
        var keys = new List<string>();
        foreach (var file in Sources("*.razor").Concat(Sources("*.cs")))
            keys.AddRange(LocalizedText().Matches(File.ReadAllText(file)).Select(m => Regex.Unescape(m.Groups[1].Value)));
        keys.AddRange(Texts.Levels.Select(Texts.Level));
        keys.AddRange(Texts.Groups.Values);
        keys.Add(Texts.Group(null));
        keys.AddRange(Texts.Units.Values);
        keys.AddRange(Texts.TrustPages.Values);
        keys.AddRange(Texts.CrawlerGroups.Values);
        keys.AddRange(Texts.CrawlerGroupHelp.Values);
        keys.AddRange(Texts.RedirectStatuses.Values);
        foreach (var rule in Core.RuleCatalog.BuiltIn)
        {
            keys.Add(rule.Title);
            keys.Add(rule.Description);
            keys.AddRange(rule.Limits.Select(l => l.Title));
        }

        // The SEO panel's labels, looked up by value (fields, "go to" places, levels).
        keys.AddRange(SeoKeys.All.Concat([SeoKeys.Headline, SeoKeys.LeadImage, "imageAlt", "body", "slug"]).Select(SeoKeys.Label));
        keys.Add(new FindingView("r", WebApi.Modules.Seo.Client.SeoLevel.Warning, "", null, new SeoLocation("x", "node"), null).PlaceLabel!);

        var assembly = typeof(SeoPageBase).Assembly;
        keys.AddRange(assembly.GetCustomAttributes<MenuLinkAttribute>().Select(a => a.Title));
        keys.AddRange(assembly.GetCustomAttributes<MenuGroupAttribute>().Select(a => a.Title));
        keys.Add(assembly.GetCustomAttribute<ClientModuleAttribute>()!.NavTitle!);
        keys.AddRange(assembly.GetCustomAttributes<DockPanelAttribute>().Select(a => a.Title));
        keys.AddRange(assembly.GetCustomAttributes<ContextPanelAttribute>().Select(a => a.Title));
        return [.. keys.Where(k => !string.IsNullOrEmpty(k) && k != "English text").Distinct()];
    }

    [GeneratedRegex(@"\bL\[""((?:[^""\\]|\\.)*)""")]
    private static partial Regex LocalizedText();

    [Fact]
    public void Every_text_has_an_arabic_translation()
    {
        var arabic = Arabic();
        var keys = Keys();

        keys.Count.ShouldBeGreaterThan(100);
        keys.Where(k => !arabic.ContainsKey(k)).ShouldBeEmpty();
    }

    [Fact]
    public void No_translation_is_left_over()
    {
        var keys = Keys().ToHashSet(StringComparer.Ordinal);

        Arabic().Keys.Where(k => k != "$comment" && !keys.Contains(k)).ShouldBeEmpty();
    }

    [Fact]
    public void Translations_keep_their_placeholders()
    {
        foreach (var (key, text) in Arabic().Where(e => e.Key != "$comment"))
        {
            var expected = Placeholder().Matches(key).Select(m => m.Value).Order().ToList();
            Placeholder().Matches(text).Select(m => m.Value).Order().ToList().ShouldBe(expected, $"\"{key}\"");
            text.ShouldNotBeNullOrWhiteSpace(key);
        }
    }

    [GeneratedRegex(@"\{\d+\}")]
    private static partial Regex Placeholder();

    [Fact]
    public void Every_group_unit_and_trust_page_of_the_api_has_a_text()
    {
        Texts.Groups.Keys.ShouldBe(Core.RuleGroups.All, ignoreOrder: true);
        Core.RuleCatalog.BuiltIn.SelectMany(r => r.Limits).Select(l => l.Unit).Distinct().ShouldAllBe(u => Texts.Units.ContainsKey(u));
        Texts.TrustPages.Keys.ShouldBe(Core.TrustPageKeys.All);
        ProfileForm.TrustPageKeys.ShouldBe(Core.TrustPageKeys.All);
    }

    [Fact]
    public void The_starter_kinds_are_those_with_starter_limits()
    {
        Core.RuleCatalog.StarterMinimumWords.Keys.Where(k => k != "post.story").ShouldAllBe(k => Texts.StarterKinds.Contains(k));
    }

    [Fact]
    public void Every_page_is_in_the_menu_only_for_those_who_set_the_policy()
    {
        var links = typeof(SeoPageBase).Assembly.GetCustomAttributes<MenuLinkAttribute>().ToList();

        links.Select(l => l.Href).ShouldBe(["seo/policy", "seo/profile", "seo/site", "seo/redirects", "seo/search-engines"], ignoreOrder: true);
        // The Search engines page is for those who may tell search engines (seo.notify); the others are for the policy's.
        links.Where(l => l.Href != "seo/search-engines").ShouldAllBe(l => l.Permissions!.SequenceEqual(new[] { "seo.policy" }));
        links.Single(l => l.Href == "seo/search-engines").Permissions.ShouldBe(["seo.notify"]);
    }

    [Fact]
    public void The_arabic_file_ships_inside_the_module()
    {
        using var stream = typeof(SeoPageBase).Assembly.GetManifestResourceStream("i18n/ar.json");

        stream.ShouldNotBeNull();
        using var reader = new StreamReader(stream);
        JsonSerializer.Deserialize<Dictionary<string, string>>(reader.ReadToEnd())!.ShouldContainKey("SEO policy");
    }

    [Fact]
    public void The_stylesheet_mirrors_in_rtl_and_takes_its_colours_from_the_theme()
    {
        var css = File.ReadAllText(Path.Combine(ModuleDir, "wwwroot", "seo.css"));

        PhysicalSide().Matches(css).Select(m => m.Value).ShouldBeEmpty();
        HexColour().Matches(css).Select(m => m.Value).ShouldBeEmpty();
        RawColourFunction().Matches(css).Select(m => m.Value).ShouldBeEmpty();
        Regex.Matches(css, @"var\(--(?!mud-)[\w-]+").Select(m => m.Value).ShouldBeEmpty();
    }

    [GeneratedRegex(@"(?:(?:margin|padding|border)-(?:left|right)|(?<![-\w])(?:left|right)\s*:|text-align\s*:\s*(?:left|right)|float\s*:\s*(?:left|right))")]
    private static partial Regex PhysicalSide();

    [GeneratedRegex(@"#[0-9a-fA-F]{3,8}\b")]
    private static partial Regex HexColour();

    [GeneratedRegex(@"\b(?:rgba?|hsla?)\((?!\s*var\()")]
    private static partial Regex RawColourFunction();

    [Fact]
    public void Every_page_is_on_the_module_route_prefix()
    {
        var routes = typeof(SeoPageBase).Assembly.GetTypes()
            .SelectMany(t => t.GetCustomAttributes<Microsoft.AspNetCore.Components.RouteAttribute>())
            .Select(r => r.Template).ToList();

        routes.ShouldBe(["/seo/policy", "/seo/profile", "/seo/site", "/seo/redirects", "/seo/search-engines"], ignoreOrder: true);
    }
}
