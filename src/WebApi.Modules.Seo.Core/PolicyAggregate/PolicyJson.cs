using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace soft.square.net.WebApi.Modules.Seo.Core.PolicyAggregate;

/// <summary>
/// How a policy version is stored: web JSON (camelCase, levels as words), without nulls. Unknown properties are
/// ignored on read, so a version saved by a later release still opens.
/// </summary>
public static class PolicyJson
{
    public static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = false,
        // Arabic and other scripts are stored as they are, not as \u escapes: the document is stored, never put in a page.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static string Write(PolicyDocument policy) => JsonSerializer.Serialize(policy, Options);

    public static PolicyDocument Read(string json)
    {
        var policy = JsonSerializer.Deserialize<PolicyDocument>(json, Options) ?? PolicyDocument.Empty;
        // A stored document always has both parts, even when a writer left one out.
        return new PolicyDocument(policy.Rules ?? [], policy.Profiles ?? new Dictionary<string, PublicationProfile>(), policy.Linking,
            policy.Site, policy.Publication);
    }
}
