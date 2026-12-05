using soft.square.net.WebApi.Modules.Seo.UseCases.Checks.Rules;

namespace soft.square.net.WebApi.Modules.Seo.UseCases.Checks;

/// <summary>
/// The page rules this module measures (page-rules.md), one per rule key of the catalog. The catalog's other rules
/// (duplicates, the about concept, keywords, links, authors, noindex in news, title style) come in later
/// waves; until then a check lists them under <c>notChecked</c>.
/// </summary>
public static class BuiltInPageRules
{
    public static IReadOnlyList<IPageRule> All { get; } =
    [
        new LeadImageAlt(), new ImageAltRequired(), new ImageAltQuality(), new LeadImageMinWidth(), new LeadImageWidth(), new LeadImageRequired(),
        new HeadlineRequired(), new TitleWidth(), new NewsHeadlineLength(),
        new DescriptionRequired(), new DescriptionLength(),
        new OpenGraphSet(), new XSet(),
        new BodyMinWords(), new SubheadingGap(), new ParagraphLength(),
        new SlugLength(),
        new StrongMatchMissing(),
        new TranslationComplete(),
        new RichResultComplete(),
        new HeadingStructure()
    ];
}
