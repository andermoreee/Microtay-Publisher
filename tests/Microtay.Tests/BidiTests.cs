using Microtay.Text;

namespace Microtay.Tests;

public class BidiTests
{
    [Fact]
    public void PureHebrewIsOneRtlRun()
    {
        var runs = IcuBidi.VisualRuns("שלום עולם", paragraphRtl: true);
        Assert.Equal([new BidiRun(0, 9, true)], runs);
    }

    [Fact]
    public void EnglishInsideHebrewParagraphIsAnLtrRunInVisualOrder()
    {
        const string text = "גרסה Publisher 2021 חדשה";
        var runs = IcuBidi.VisualRuns(text, paragraphRtl: true);
        // Visual order, left to right: "חדשה", then "Publisher 2021", then "גרסה".
        Assert.Equal(3, runs.Count);
        Assert.True(runs[0].Rtl);
        Assert.Equal("חדשה", text.Substring(runs[0].Start, runs[0].Length).Trim());
        Assert.False(runs[1].Rtl);
        Assert.Equal("Publisher 2021", text.Substring(runs[1].Start, runs[1].Length).Trim());
        Assert.True(runs[2].Rtl);
    }

    [Fact]
    public void NumbersInHebrewStayLeftToRight()
    {
        const string text = "מחיר 1,250 ש\"ח";
        var runs = IcuBidi.VisualRuns(text, paragraphRtl: true);
        var number = runs.Single(r => !r.Rtl);
        Assert.Equal("1,250", text.Substring(number.Start, number.Length));
    }

    [Theory]
    [InlineData("שלום world", true)]
    [InlineData("hello עולם", false)]
    [InlineData("  (2021) שלום", true)]
    [InlineData("123 - 456", null)]
    [InlineData("", null)]
    public void FirstStrongDirection(string text, bool? rtl) => Assert.Equal(rtl, IcuBidi.FirstStrongIsRtl(text));
}
