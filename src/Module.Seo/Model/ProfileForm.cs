using soft.square.net.WebApi.Modules.Seo.Client;

namespace soft.square.net.Module.Seo.Model;

/// <summary>
/// The publication profile page's editable copy of one language's profile. Empty boxes are left out when saved;
/// the API trims, checks the addresses and adds the X handle's <c>@</c>.
/// </summary>
public sealed class ProfileForm
{
    /// <summary>The schema.org trust-page properties, in the order the page lists them.</summary>
    public static IReadOnlyList<string> TrustPageKeys { get; } =
    [
        "publishingPrinciples", "correctionsPolicy", "ethicsPolicy", "masthead", "ownershipFundingInfo",
        "actionableFeedbackPolicy", "verificationFactCheckingPolicy", "unnamedSourcesPolicy"
    ];

    public string? Name { get; set; }
    public string? AlternateName { get; set; }
    public ImageForm Logo { get; init; } = new();
    public ImageForm AmpLogo { get; init; } = new();

    /// <summary>One address per line.</summary>
    public string? SameAs { get; set; }

    public string? PrimaryHost { get; set; }
    public Dictionary<string, string?> TrustPages { get; init; } = TrustPageKeys.ToDictionary(k => k, _ => (string?)null);
    public string? XHandle { get; set; }
    public string? GoogleNewsName { get; set; }

    /// <summary>The home page's description in this language.</summary>
    public string? Description { get; set; }

    public static ProfileForm From(PublicationProfile? profile)
    {
        var form = new ProfileForm
        {
            Name = profile?.Name,
            AlternateName = profile?.AlternateName,
            Logo = ImageForm.From(profile?.Logo),
            AmpLogo = ImageForm.From(profile?.AmpLogo),
            SameAs = profile?.SameAs is { Count: > 0 } links ? string.Join("\n", links) : null,
            PrimaryHost = profile?.PrimaryHost,
            XHandle = profile?.XHandle,
            GoogleNewsName = profile?.GoogleNewsName,
            Description = profile?.Description
        };
        foreach (var (key, url) in profile?.TrustPages ?? new Dictionary<string, string>()) form.TrustPages[key] = url;
        return form;
    }

    public PublicationProfile ToProfile()
    {
        var links = (SameAs ?? "").Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var pages = TrustPages.Where(p => !string.IsNullOrWhiteSpace(p.Value)).ToDictionary(p => p.Key, p => p.Value!.Trim());
        return new PublicationProfile
        {
            Name = Clean(Name),
            AlternateName = Clean(AlternateName),
            Logo = Logo.ToImage(),
            AmpLogo = AmpLogo.ToImage(),
            SameAs = links.Length == 0 ? null : links,
            PrimaryHost = Clean(PrimaryHost),
            TrustPages = pages.Count == 0 ? null : pages,
            XHandle = Clean(XHandle),
            GoogleNewsName = Clean(GoogleNewsName),
            Description = Clean(Description)
        };
    }

    /// <summary>True when nothing is filled in: such a language is not saved.</summary>
    public bool IsEmpty
    {
        get
        {
            var p = ToProfile();
            return p.Name is null && p.AlternateName is null && p.Logo is null && p.AmpLogo is null && p.SameAs is null
                   && p.PrimaryHost is null && p.TrustPages is null && p.XHandle is null && p.GoogleNewsName is null
                   && p.Description is null;
        }
    }

    internal static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

/// <summary>A profile image: picked from Storage (its id and public address), or an address typed in.</summary>
public sealed class ImageForm
{
    public string? AssetId { get; set; }
    public string? Url { get; set; }
    public int? Width { get; set; }
    public int? Height { get; set; }

    public static ImageForm From(ProfileImage? image) =>
        new() { AssetId = image?.AssetId, Url = image?.Url, Width = image?.Width, Height = image?.Height };

    public ProfileImage? ToImage() => ProfileForm.Clean(Url) is { } url
        ? new ProfileImage { AssetId = ProfileForm.Clean(AssetId), Url = url, Width = Width, Height = Height }
        : null;

    public void Clear()
    {
        AssetId = Url = null;
        Width = Height = null;
    }
}
