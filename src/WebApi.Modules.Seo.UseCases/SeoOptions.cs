namespace soft.square.net.WebApi.Modules.Seo.UseCases;

/// <summary>Module settings (section <c>Seo</c>; defaults in the manifest, changed on the Host Modules page).</summary>
public sealed class SeoOptions
{
    /// <summary>The largest page a list (the policy's history) returns.</summary>
    public int MaxPageSize { get; set; } = 100;
}
