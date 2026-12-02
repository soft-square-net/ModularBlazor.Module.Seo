namespace soft.square.net.Seo.Linking.Tests;

/// <summary>
/// The label index the keyword suggestions count with: the keyword linker's matching (case, Arabic proclitics and
/// letter forms, the longest label first, whole words only) over many labels at once.
/// </summary>
public class LabelIndexTests
{
    private static readonly (int, string)[] Labels =
        [(1, "Cairo"), (2, "New Cairo"), (3, "metro line"), (4, "القاهرة"), (5, "القاهرة الجديدة"), (6, "مترو")];

    [Fact]
    public void English_matches_are_whole_words_in_reading_order_and_the_longest_label_wins()
    {
        var index = new LabelIndex(Labels, "en");

        index.Find("CAIRO and New Cairo, the Metro Line; Cairos and Cairoscope.").ShouldBe(
            [(1, "CAIRO"), (2, "New Cairo"), (3, "Metro Line")]);
        index.Find(null).ShouldBeEmpty();
        new LabelIndex([], "en").Find("Cairo").ShouldBeEmpty();
    }

    [Fact]
    public void Arabic_matches_take_the_proclitics_and_keep_the_words_as_written()
    {
        var index = new LabelIndex(Labels, "ar");

        index.Find("وبالقاهرة محطة، والقاهرة الجديدة تنتظر لمترو القاهريين.").ShouldBe(
            [(4, "وبالقاهرة"), (5, "والقاهرة الجديدة"), (6, "لمترو")]);
        index.Forms.ShouldBeGreaterThan(Labels.Length); // the Arabic labels have more than one written form
    }
}
