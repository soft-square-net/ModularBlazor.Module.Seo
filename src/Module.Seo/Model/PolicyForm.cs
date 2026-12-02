using System.Text.Json;
using soft.square.net.WebApi.Modules.Seo.Client;

namespace soft.square.net.Module.Seo.Model;

/// <summary>
/// The policy page's editable copy of a policy version: one row per rule, in the catalog's order (rules the version
/// names that no installed module provides come last). A limit left empty takes the less specific value (the rule's
/// default, or the rule's own setting for an override). <see cref="ToSave"/> writes it back the way the API takes it.
/// </summary>
public sealed class PolicyForm
{
    public int BasedOn { get; set; }
    public bool IsStarter { get; init; }
    public List<RuleRow> Rules { get; init; } = [];

    /// <summary>The publication profile, kept as it was loaded: the profile page edits it.</summary>
    public IDictionary<string, PublicationProfile> Profiles { get; set; } = new Dictionary<string, PublicationProfile>();

    /// <summary>The keyword link settings.</summary>
    public LinkingForm Linking { get; init; } = new();

    /// <summary>True when the version was saved before the keyword link settings: they show the starter ones.</summary>
    public bool LinkingIsNew { get; init; }

    public static PolicyForm From(PolicyDto policy, IReadOnlyList<RuleDefinition> catalog)
    {
        var byKey = policy.Rules.ToDictionary(r => r.Rule, StringComparer.Ordinal);
        var rows = new List<RuleRow>();
        foreach (var definition in catalog)
        {
            if (byKey.Remove(definition.Key, out var setting))
                rows.Add(RuleRow.From(setting, definition, isNew: policy.NewRules.Contains(definition.Key)));
        }
        rows.AddRange(byKey.Values.Select(s => RuleRow.From(s, null, isNew: false)));
        return new PolicyForm
        {
            BasedOn = policy.Version,
            IsStarter = policy.IsStarter,
            Rules = rows,
            Profiles = new Dictionary<string, PublicationProfile>(policy.Profiles, StringComparer.Ordinal),
            Linking = LinkingForm.From(policy.Linking),
            LinkingIsNew = policy.LinkingIsNew
        };
    }

    public PolicySave ToSave(string? comment) => new()
    {
        BasedOn = BasedOn,
        Rules = [.. Rules.Select(r => r.ToSetting())],
        Profiles = Profiles,
        Linking = Linking.ToSettings(),
        Comment = string.IsNullOrWhiteSpace(comment) ? null : comment.Trim()
    };

    /// <summary>The rules and keyword link settings as they would be saved, to tell whether anything changed.</summary>
    public string Fingerprint() => JsonSerializer.Serialize(new { Rules = Rules.Select(r => r.ToSetting()), Linking = Linking.ToSettings() });

    /// <summary>The post kinds and languages the overrides name, so the pickers offer them even when the lists do not.</summary>
    public IEnumerable<string> NamedKinds() => Rules.SelectMany(r => r.Overrides).Select(o => o.PostKind).OfType<string>();

    public IEnumerable<string> NamedLanguages() => Rules.SelectMany(r => r.Overrides).Select(o => o.Language).OfType<string>();
}

/// <summary>
/// The keyword link settings on the policy page: on or off, links per post, the <c>rel</c> of links to other sites,
/// and the tag pages' path (empty while the site has none).
/// </summary>
public sealed class LinkingForm
{
    public bool Enabled { get; set; } = true;
    public int MaxLinks { get; set; } = 10;
    public string? Rel { get; set; }
    public string? TagPrefix { get; set; }

    public static LinkingForm From(LinkingSettings? settings) => settings is null
        ? new LinkingForm()
        : new LinkingForm { Enabled = settings.Enabled, MaxLinks = settings.MaxLinks, Rel = settings.Rel, TagPrefix = settings.TagPrefix };

    public LinkingSettings ToSettings() => new()
    {
        Enabled = Enabled,
        MaxLinks = MaxLinks,
        Rel = string.IsNullOrWhiteSpace(Rel) ? null : Rel.Trim(),
        TagPrefix = string.IsNullOrWhiteSpace(TagPrefix) ? null : TagPrefix.Trim()
    };
}

/// <summary>One rule on the policy page.</summary>
public sealed class RuleRow
{
    public string Key { get; init; } = "";

    /// <summary>Null when no installed module provides the rule: it is kept in the policy and never run.</summary>
    public RuleDefinition? Definition { get; init; }

    /// <summary>The rule exists but the version did not name it: it is shown at its starter setting.</summary>
    public bool IsNew { get; init; }

    public SeoLevel Level { get; set; }

    /// <summary>Every limit the rule takes (and any the version sets that it does not know), null when left to the default.</summary>
    public Dictionary<string, int?> Limits { get; init; } = new(StringComparer.Ordinal);

    public List<OverrideRow> Overrides { get; init; } = [];

    public bool Available => Definition is not null;

    public string Title => Definition?.Title ?? Key;

    public IEnumerable<LimitDefinition> LimitDefinitions => Definition?.Limits ?? [];

    public static RuleRow From(RuleSetting setting, RuleDefinition? definition, bool isNew)
    {
        var row = new RuleRow { Key = setting.Rule, Definition = definition, IsNew = isNew, Level = setting.Level };
        foreach (var limit in definition?.Limits ?? []) row.Limits[limit.Key] = null;
        foreach (var (key, value) in setting.Limits ?? new Dictionary<string, int>()) row.Limits[key] = value;
        row.Overrides.AddRange((setting.Overrides ?? []).Select(o => OverrideRow.From(o, definition)));
        return row;
    }

    /// <summary>A new override for every post of a kind or language, changing nothing yet.</summary>
    public OverrideRow AddOverride(string? postKind, string? language)
    {
        var row = new OverrideRow { PostKind = postKind, Language = language };
        foreach (var limit in LimitDefinitions) row.Limits[limit.Key] = null;
        Overrides.Add(row);
        return row;
    }

    /// <summary>The value an empty limit box stands for: the rule's default.</summary>
    public int? DefaultOf(string limit) => Definition?.Limits.FirstOrDefault(l => l.Key == limit)?.Starter;

    public RuleSetting ToSetting() => new()
    {
        Rule = Key,
        Level = Level,
        Limits = Set(Limits),
        Overrides = Overrides.Count == 0 ? null : [.. Overrides.Select(o => o.ToOverride())]
    };

    internal static IDictionary<string, int>? Set(Dictionary<string, int?> limits)
    {
        var set = limits.Where(l => l.Value is not null).ToDictionary(l => l.Key, l => l.Value!.Value, StringComparer.Ordinal);
        return set.Count == 0 ? null : set;
    }
}

/// <summary>A rule's level or limits for one post kind, one language, or both.</summary>
public sealed class OverrideRow
{
    public string? PostKind { get; set; }
    public string? Language { get; set; }

    /// <summary>Null: the rule's own level.</summary>
    public SeoLevel? Level { get; set; }

    public Dictionary<string, int?> Limits { get; init; } = new(StringComparer.Ordinal);

    public static OverrideRow From(RuleOverride o, RuleDefinition? definition)
    {
        var row = new OverrideRow { PostKind = o.PostKind, Language = o.Language, Level = o.Level };
        foreach (var limit in definition?.Limits ?? []) row.Limits[limit.Key] = null;
        foreach (var (key, value) in o.Limits ?? new Dictionary<string, int>()) row.Limits[key] = value;
        return row;
    }

    public RuleOverride ToOverride() => new()
    {
        PostKind = Clean(PostKind),
        Language = Clean(Language),
        Level = Level,
        Limits = RuleRow.Set(Limits)
    };

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim().ToLowerInvariant();
}
