using System.Text.Json;
using System.Text.Json.Serialization;

namespace soft.square.net.WebApi.Modules.Seo.Core.PolicyAggregate;

/// <summary>
/// What a rule does in the policy: nothing, a warning the editor sees, or a block that stops publishing until it is
/// fixed (or the desk overrides it, Content's <c>content.publish-override</c>). Written in JSON as <c>off</c>,
/// <c>warning</c>, <c>blocks</c>, the same words as the platform's <c>PublishCheckLevel</c>; read in any case, since
/// the generated .NET client writes <c>Off</c>, <c>Warning</c>, <c>Blocks</c>.
/// </summary>
[JsonConverter(typeof(SeoLevelJsonConverter))]
public enum SeoLevel
{
    Off,
    Warning,
    Blocks
}

/// <summary>Levels as camelCase words; reading ignores case. Numbers are refused.</summary>
public sealed class SeoLevelJsonConverter() : JsonStringEnumConverter<SeoLevel>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);
