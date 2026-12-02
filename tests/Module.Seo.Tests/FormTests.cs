using System.Text.Json;
using soft.square.net.Module.Seo.Model;
using soft.square.net.WebApi.Modules.Seo.Client;
using Core = soft.square.net.WebApi.Modules.Seo.Core.PolicyAggregate;

namespace soft.square.net.Module.Seo.Tests;

/// <summary>The pages' editable copies of the policy and the profile, and what they send.</summary>
public class FormTests
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    /// <summary>The catalog as the API sends it, read by the generated client.</summary>
    private static IReadOnlyList<RuleDefinition> Catalog { get; } =
        JsonSerializer.Deserialize<List<RuleDefinition>>(JsonSerializer.Serialize(Core.RuleCatalog.BuiltIn, Web), Web)!;

    /// <summary>The starter policy as the API sends it.</summary>
    private static PolicyDto Starter() =>
        JsonSerializer.Deserialize<PolicyDto>(JsonSerializer.Serialize(new
        {
            version = 0,
            isStarter = true,
            rules = Core.StarterPolicy.Create().Rules,
            profiles = new Dictionary<string, Core.PublicationProfile>(),
            newRules = Array.Empty<string>(),
            unavailableRules = Array.Empty<string>(),
            linking = Core.StarterPolicy.Create().Linking,
            linkingIsNew = false
        }, Web), Web)!;

    [Fact]
    public void Levels_cross_between_client_and_server_in_both_directions()
    {
        // The server writes words in lower case; the generated client reads them.
        Catalog.Single(r => r.Key == "headline-required").StarterLevel.ShouldBe(SeoLevel.Blocks);

        // The generated client writes Blocks; the server reads it.
        var sent = JsonSerializer.Serialize(new RuleSetting { Rule = "image-alt", Level = SeoLevel.Blocks }, Web);
        sent.ShouldContain("\"Blocks\"");
        JsonSerializer.Deserialize<Core.RuleSetting>(sent, Web)!.Level.ShouldBe(Core.SeoLevel.Blocks);
    }

    [Fact]
    public void An_untouched_starter_policy_is_saved_as_it_came()
    {
        var form = PolicyForm.From(Starter(), Catalog);

        form.BasedOn.ShouldBe(0);
        form.IsStarter.ShouldBeTrue();
        form.Rules.Select(r => r.Key).ShouldBe(Core.RuleCatalog.BuiltIn.Select(r => r.Key));
        form.Rules.ShouldAllBe(r => r.Available && !r.IsNew);

        var save = form.ToSave("  ");
        save.Comment.ShouldBeNull();
        var sent = JsonSerializer.Serialize(save, Web);
        var received = JsonSerializer.Deserialize<Core.PolicyDocument>(sent, Web)!;
        var (normalized, problems) = Core.PolicyValidation.Normalize(received, Core.RuleCatalog.Find);
        problems.ShouldBeEmpty();
        Core.PolicyJson.Write(normalized).ShouldBe(Core.PolicyJson.Write(Core.StarterPolicy.Create()));
    }

    [Fact]
    public void An_edited_rule_sends_only_what_is_set()
    {
        var form = PolicyForm.From(Starter(), Catalog);
        var before = form.Fingerprint();
        var rule = form.Rules.Single(r => r.Key == "description-length");

        rule.Limits["maxChars"] = null; // an empty box: the default
        rule.Level = SeoLevel.Blocks;
        var o = rule.AddOverride(" POST.News ", null);
        o.Limits["minChars"] = 70;
        rule.AddOverride(null, "fr"); // changes nothing yet

        form.Fingerprint().ShouldNotBe(before);
        var setting = rule.ToSetting();
        setting.Level.ShouldBe(SeoLevel.Blocks);
        setting.Limits!.Keys.ShouldBe(["minChars", "maxPixels"], ignoreOrder: true);
        // The starter policy's Arabic limits, then the two added.
        setting.Overrides!.Count.ShouldBe(3);
        setting.Overrides[0].Language.ShouldBe("ar");
        setting.Overrides[1].PostKind.ShouldBe("post.news");
        setting.Overrides[1].Limits.ShouldBe(new Dictionary<string, int> { ["minChars"] = 70 });
        setting.Overrides[2].Limits.ShouldBeNull();
        rule.DefaultOf("maxChars").ShouldBe(160);
        form.NamedKinds().ShouldContain(" POST.News ");
        form.NamedLanguages().ShouldBe(["ar", "fr"], ignoreOrder: true);
    }

    [Fact]
    public void A_rule_no_installed_module_provides_is_kept()
    {
        var policy = Starter();
        policy.Rules = [.. policy.Rules, new RuleSetting { Rule = "ai.readability", Level = SeoLevel.Warning, Limits = new Dictionary<string, int> { ["grade"] = 9 } }];

        var form = PolicyForm.From(policy, Catalog);

        var kept = form.Rules.Last();
        kept.Key.ShouldBe("ai.readability");
        kept.Available.ShouldBeFalse();
        kept.Title.ShouldBe("ai.readability");
        kept.ToSetting().Limits.ShouldBe(new Dictionary<string, int> { ["grade"] = 9 });
    }

    [Fact]
    public void A_profile_round_trips_and_empty_boxes_are_left_out()
    {
        var profile = new PublicationProfile
        {
            Name = "الجريدة",
            Logo = new ProfileImage { AssetId = "a1", Url = "/api/storage/public/a1/600x600.png", Width = 600, Height = 600 },
            SameAs = ["https://x.com/daily", "https://www.wikidata.org/wiki/Q1"],
            PrimaryHost = "www.example.com",
            TrustPages = new Dictionary<string, string> { ["masthead"] = "/about/team" },
            XHandle = "@daily"
        };

        var form = ProfileForm.From(profile);
        form.SameAs.ShouldBe("https://x.com/daily\nhttps://www.wikidata.org/wiki/Q1");
        form.TrustPages["ethicsPolicy"].ShouldBeNull();
        form.AlternateName = "  ";
        form.SameAs += "\n \n";

        var back = form.ToProfile();
        back.Name.ShouldBe("الجريدة");
        back.AlternateName.ShouldBeNull();
        back.Logo!.AssetId.ShouldBe("a1");
        back.AmpLogo.ShouldBeNull();
        back.SameAs.ShouldBe(profile.SameAs);
        back.TrustPages.ShouldBe(profile.TrustPages);
        form.IsEmpty.ShouldBeFalse();
    }

    [Fact]
    public void A_cleared_profile_is_empty()
    {
        var form = ProfileForm.From(new PublicationProfile { Logo = new ProfileImage { Url = "/logo.png" } });

        form.Logo.Clear();

        form.IsEmpty.ShouldBeTrue();
        ProfileForm.From(null).IsEmpty.ShouldBeTrue();
    }
}
