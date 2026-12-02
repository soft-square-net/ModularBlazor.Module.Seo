using soft.square.net.WebApi.Modules.Seo.Core.Checks;

namespace soft.square.net.WebApi.Modules.Seo.UnitTests.Core;

/// <summary>
/// Measuring titles and descriptions in pixels, Latin and Arabic, against widths Windows' own text renderer (GDI, with
/// Arabic shaping) gives for the same text in Arial; and counting words and characters.
/// </summary>
public class TextMeasureTests
{
    // Reference widths: GDI's TextRenderer.MeasureText, Arial at 1000 px, scaled (tools/glyph-widths.ps1 measures the same way).
    private const string EnglishDescription = "The new line links Giza to New Cairo and will carry a million riders a day, the transport minister said on Sunday.";
    private const string EnglishTitle = "Cairo opens metro Line 4 as the city's population passes twenty million people";
    private const string ArabicDescription = "يربط الخط الجديد الجيزة بالقاهرة الجديدة ويخدم مليون راكب يوميا، كما قال وزير النقل يوم الأحد في مؤتمر صحفي.";
    private const string ArabicTitle = "افتتاح الخط الرابع لمترو القاهرة مع تجاوز عدد سكان المدينة عشرين مليون نسمة";

    [Theory]
    [InlineData(EnglishTitle, 702)]
    [InlineData(EnglishDescription, 993)]
    [InlineData(ArabicTitle, 522)]
    [InlineData(ArabicDescription, 747)]
    public void A_title_is_measured_as_Arial_draws_it_at_20_px(string text, int gdiWidth)
    {
        var width = TextMeasure.TitlePixels(text);

        // Within 4%: kerning and GDI's rounding are left out.
        Math.Abs(width - gdiWidth).ShouldBeLessThanOrEqualTo((int)(gdiWidth * 0.04), $"measured {width}, GDI {gdiWidth}");
    }

    [Fact]
    public void A_description_is_measured_at_13_px()
    {
        TextMeasure.DescriptionPixels(EnglishDescription).ShouldBe(TextMeasure.Pixels(EnglishDescription, 13));
        // 160 English characters come to about Google's 920 px, the limits the starter policy pairs.
        Math.Abs(TextMeasure.DescriptionPixels(EnglishDescription + " " + EnglishDescription[..45]) - 920).ShouldBeLessThan(60);
    }

    [Fact]
    public void Arabic_is_measured_separately_narrower_than_English_per_character()
    {
        var arabic = TextMeasure.TitlePixels(ArabicTitle) / (double)ArabicTitle.Length;
        var english = TextMeasure.TitlePixels(EnglishTitle) / (double)EnglishTitle.Length;

        arabic.ShouldBeLessThan(english * 0.85);
        // Joined letters are narrower than the same letters apart.
        TextMeasure.TitlePixels("بببب").ShouldBeLessThan(TextMeasure.TitlePixels("ب ب ب ب") - 3 * TextMeasure.TitlePixels(" "));
    }

    [Fact]
    public void Arabic_marks_and_direction_marks_take_no_width()
    {
        TextMeasure.TitlePixels("مُحَمَّد").ShouldBe(TextMeasure.TitlePixels("محمد"));
        TextMeasure.TitlePixels("‏خبر‎").ShouldBe(TextMeasure.TitlePixels("خبر"));
    }

    [Fact]
    public void Unknown_scripts_are_measured_wide_never_short()
    {
        TextMeasure.TitlePixels("新闻标题").ShouldBe(4 * (int)(TextMeasure.UnknownEm * 20));
        TextMeasure.TitlePixels("Big 🎉 news").ShouldBeGreaterThan(TextMeasure.TitlePixels("Big news"));
    }

    [Theory]
    [InlineData("", 0)]
    [InlineData("   ", 0)]
    [InlineData("Cairo opens metro Line 4", 5)]
    [InlineData("Line 4 – opens today", 4)] // a dash alone is not a word
    [InlineData("وبالمحطات الجديدة والقطارات", 3)] // clitics stay in their word
    [InlineData("افتتح الخط\nالرابع\tاليوم", 4)]
    public void Words_are_split_on_white_space_only(string text, int words) => TextMeasure.Words(text).ShouldBe(words);

    [Fact]
    public void Characters_are_what_a_reader_sees()
    {
        TextMeasure.Characters("Café").ShouldBe(4);
        TextMeasure.Characters("Café").ShouldBe(4);
        TextMeasure.Characters("مُحَمَّد").ShouldBe(4);
        TextMeasure.Characters("👍🏽 ok").ShouldBe(4);
    }

    [Fact]
    public void A_paragraph_is_pointed_at_by_its_first_words() =>
        TextMeasure.FirstWords("one two three four five six seven eight").ShouldBe("one two three four five six …");
}
