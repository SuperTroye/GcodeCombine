using GcodeCombine;

namespace Tests;

public class GcodeParserTests
{
    [Theory]
    [InlineData("G1 X10 (move) Y5", "G1 X10  Y5")]
    [InlineData("M5; stop spindle", "M5")]
    [InlineData("(only a comment)", "")]
    [InlineData("G0 Z5 (a; b) X1", "G0 Z5  X1")]
    [InlineData("  G90  ", "G90")]
    public void StripComments_RemovesParenAndSemicolonComments(string line, string expected)
    {
        Assert.Equal(expected, GcodeParser.StripComments(line));
    }

    [Fact]
    public void ParseWords_ReadsLettersAndNumbers()
    {
        var words = GcodeParser.ParseWords("G1 X-1.5 Y.25 F1066.8");

        Assert.Equal(
            new[] { new GcodeWord('G', 1), new GcodeWord('X', -1.5), new GcodeWord('Y', 0.25), new GcodeWord('F', 1066.8) },
            words);
    }

    [Fact]
    public void ParseWords_HandlesLowerCaseSpacesAndNoSeparators()
    {
        var words = GcodeParser.ParseWords("g 1x10y 20");

        Assert.Equal(new[] { new GcodeWord('G', 1), new GcodeWord('X', 10), new GcodeWord('Y', 20) }, words);
    }

    [Fact]
    public void ParseWords_IgnoresWordsInsideComments()
    {
        var words = GcodeParser.ParseWords("(T9 M6 in a comment) G0 Z5");

        Assert.Equal(new[] { new GcodeWord('G', 0), new GcodeWord('Z', 5) }, words);
    }

    [Fact]
    public void ParseCommandWords_DropsLineNumbers()
    {
        var words = GcodeParser.ParseCommandWords("N120 M5");

        Assert.Equal(new[] { new GcodeWord('M', 5) }, words);
    }

    [Theory]
    [InlineData("%", true)]
    [InlineData(" % ", true)]
    [InlineData("G90", false)]
    public void IsPercentLine(string line, bool expected) => Assert.Equal(expected, GcodeParser.IsPercentLine(line));

    [Theory]
    [InlineData("(comment)", true)]
    [InlineData("; comment", true)]
    [InlineData("", false)]
    [InlineData("G0 X1 (comment)", false)]
    public void IsCommentOnly(string line, bool expected) => Assert.Equal(expected, GcodeParser.IsCommentOnly(line));

    [Theory]
    [InlineData("O1001", true)]
    [InlineData("O1001 (program)", true)]
    [InlineData("G0 X0", false)]
    public void IsProgramNumberLine(string line, bool expected) => Assert.Equal(expected, GcodeParser.IsProgramNumberLine(line));

    [Fact]
    public void GcodeWord_Is_ComparesLetterAndValue()
    {
        var word = new GcodeWord('M', 5);

        Assert.True(word.Is('M', 5));
        Assert.False(word.Is('M', 50));
        Assert.False(word.Is('G', 5));
    }
}
