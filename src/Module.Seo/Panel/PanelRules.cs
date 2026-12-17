using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using soft.square.net.DynamicFields.Rendering;
using soft.square.net.DynamicFields.Rendering.Logic;
using soft.square.net.DynamicFields.Rendering.Model;

namespace soft.square.net.Module.Seo.Panel;

/// <summary>
/// The value rules of the field version a post is made with (DynamicFields' docs/field-rules.md: "show when" conditions
/// and formulas), for the panel's previews. Worked out in the browser with DynamicFields' own rules engine, the one the
/// page and the checks use (<c>DynamicFields.Rendering</c>, shipped beside this assembly). Only <see cref="Engine"/>
/// touches that assembly, so a client module installed without it still opens the panel.
/// </summary>
public sealed class PanelRules
{
    private readonly Func<JsonObject, IReadOnlyDictionary<string, JsonNode?>> _decide;

    private PanelRules(string titleKey, Func<JsonObject, IReadOnlyDictionary<string, JsonNode?>> decide)
    {
        TitleKey = titleKey;
        _decide = decide;
    }

    /// <summary>The kind's title value: the page's title when the post has no SEO title (<c>headline</c> as a rule).</summary>
    public string TitleKey { get; }

    /// <summary>
    /// The rules in DynamicFields' answer for a field version (<c>GET /api/dynamicfields/fields/{key}/versions/{n}</c>).
    /// Null when there is nothing to apply: no value of the field has a rule, the answer is not a field, or the rules
    /// engine cannot be loaded.
    /// </summary>
    public static PanelRules? Read(string answer)
    {
        try
        {
            return Engine.Read(answer);
        }
        catch (Exception e) when (e is JsonException or IOException or BadImageFormatException or TypeLoadException or MissingMemberException)
        {
            // IOException: DynamicFields.Rendering is not beside the module. TypeLoadException: one from before the rules.
            return null;
        }
    }

    /// <summary>
    /// What the rules make of a post's <paramref name="values"/>, for the values they decide: null for one its condition
    /// hides, the result for a calculated one (null when it comes out empty). A value that is not in the answer is as given.
    /// </summary>
    public IReadOnlyDictionary<string, JsonNode?> Decide(JsonObject values) => _decide(values);

    private static class Engine
    {
        // Not inlined: the assembly is looked for when this is compiled, which has to be inside Read's try.
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static PanelRules? Read(string answer)
        {
            using var document = JsonDocument.Parse(answer);
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("field", out var json)
                || json.Deserialize<RenderField>(RenderJson.Options) is not { Properties: not null } field) return null;
            var values = RenderLogic.ValuesOf(field);
            if (!ValueLogic.HasRules(values)) return null;
            return new PanelRules(SeoRoles.TitleOf(field)?.Key ?? SeoKeys.Headline, content => Decide(values, content));
        }

        private static IReadOnlyDictionary<string, JsonNode?> Decide(IReadOnlyList<LogicValue> values, JsonObject content)
        {
            var state = ValueLogic.Evaluate(values, JsonSerializer.SerializeToElement(content));
            var decided = new Dictionary<string, JsonNode?>(StringComparer.Ordinal);
            foreach (var value in values)
                if (!state.IsVisible(value.Key) || state.IsCalculated(value.Key))
                    decided[value.Key] = state.Get(value.Key) is { } result ? JsonNode.Parse(result.GetRawText()) : null;
            return decided;
        }
    }
}
