using System.Globalization;
using System.Text.Json;

namespace soft.square.net.Module.Seo.Panel;

/// <summary>
/// Preview addresses for Storage images, from <c>GET /api/storage/items/{id}/image</c>: a rendition's address is
/// <c>{path}/{width}x{height}/{slug}.{webp|jpg}?v={version}</c>; <c>path</c> is null for a file without a public address.
/// </summary>
public static class SocialImages
{
    /// <summary>A social card's shape (Open Graph's 1200 × 630).</summary>
    public const double CardRatio = 1.91;

    /// <summary>The preview's width: wide enough for the panel, small enough to load fast.</summary>
    public const int PreviewWidth = 600;

    /// <summary>
    /// The rendition nearest a social card's shape at about <see cref="PreviewWidth"/> px wide (the smallest at least that
    /// wide, else the widest), as an absolute address on <paramref name="origin"/> when the path is relative. Null without a
    /// public path or any size.
    /// </summary>
    public static string? RenditionUrl(JsonElement info, Uri? origin)
    {
        if (info.ValueKind != JsonValueKind.Object || Text(info, "path") is not { Length: > 0 } path) return null;
        var slug = Text(info, "slug") ?? "image";
        var version = Text(info, "version");

        var sizes = new List<(int Width, int Height, double Ratio)>();
        if (info.TryGetProperty("crops", out var crops) && crops.ValueKind == JsonValueKind.Array)
            foreach (var crop in crops.EnumerateArray())
            {
                var ratio = crop.TryGetProperty("ratio", out var r) && r.TryGetDouble(out var rv) ? rv : 0;
                if (crop.TryGetProperty("sizes", out var list) && list.ValueKind == JsonValueKind.Array)
                    foreach (var size in list.EnumerateArray())
                        if (size.TryGetProperty("width", out var w) && w.TryGetInt32(out var wv) && size.TryGetProperty("height", out var h)
                            && h.TryGetInt32(out var hv) && wv > 0 && hv > 0)
                            sizes.Add((wv, hv, ratio > 0 ? ratio : (double)wv / hv));
            }
        if (sizes.Count == 0) return null;

        var nearest = sizes.Min(s => Math.Abs(s.Ratio - CardRatio));
        var shaped = sizes.Where(s => Math.Abs(s.Ratio - CardRatio) - nearest < 0.01).ToList();
        var pick = shaped.Where(s => s.Width >= PreviewWidth).OrderBy(s => s.Width).FirstOrDefault();
        if (pick.Width == 0) pick = shaped.OrderByDescending(s => s.Width).First();

        var format = info.TryGetProperty("formats", out var formats) && formats.ValueKind == JsonValueKind.Array
                     && formats.EnumerateArray().Any(f => f.ValueKind == JsonValueKind.String && f.GetString() == "webp")
            ? "webp"
            : "jpg";
        var url = string.Create(CultureInfo.InvariantCulture,
            $"{path.TrimEnd('/')}/{pick.Width}x{pick.Height}/{Uri.EscapeDataString(slug)}.{format}");
        if (!string.IsNullOrEmpty(version)) url += "?v=" + Uri.EscapeDataString(version);
        // Absolute only with a web scheme: on Unix "/api/..." also parses as an absolute file URI.
        var isWeb = Uri.TryCreate(url, UriKind.Absolute, out var absolute) && (absolute.Scheme == Uri.UriSchemeHttp || absolute.Scheme == Uri.UriSchemeHttps);
        return origin is not null && !isWeb ? new Uri(origin, url).ToString() : url;
    }

    private static string? Text(JsonElement o, string name) =>
        o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
