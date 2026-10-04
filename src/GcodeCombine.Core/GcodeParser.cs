using System.Globalization;
using System.Text;

namespace GcodeCombine;

/// <summary>
/// A single G-code word, e.g. <c>G1</c>, <c>X10.5</c> or <c>M3</c>.
/// </summary>
public readonly record struct GcodeWord(char Letter, double Value)
{
    /// <summary>True when this word has the given letter and (integer) value, e.g. <c>Is('M', 5)</c>.</summary>
    public bool Is(char letter, double value) => Letter == letter && Math.Abs(Value - value) < 1e-9;

    public override string ToString() => $"{Letter}{Value.ToString(CultureInfo.InvariantCulture)}";
}

/// <summary>
/// Minimal G-code tokenizer. Understands GRBL-style comments: <c>( ... )</c> and <c>; ...</c> to end of line,
/// optional line numbers (<c>N120</c>), whitespace inside words (<c>G 1</c>) and lower-case letters.
/// </summary>
public static class GcodeParser
{
    /// <summary>Removes all comments from a line and trims it.</summary>
    public static string StripComments(string line)
    {
        var sb = new StringBuilder(line.Length);
        int depth = 0;

        foreach (char c in line)
        {
            if (depth == 0 && c == ';')
                break;

            if (c == '(')
            {
                depth++;
                continue;
            }

            if (c == ')')
            {
                if (depth > 0) depth--;
                continue;
            }

            if (depth == 0)
                sb.Append(c);
        }

        return sb.ToString().Trim();
    }

    /// <summary>Parses the words of a line, ignoring comments. Line numbers (N words) are included.</summary>
    public static IReadOnlyList<GcodeWord> ParseWords(string line)
    {
        string code = StripComments(line);
        var words = new List<GcodeWord>();
        int i = 0;

        while (i < code.Length)
        {
            char c = code[i];
            if (!char.IsLetter(c))
            {
                i++; // whitespace, '%' and anything else unexpected
                continue;
            }

            char letter = char.ToUpperInvariant(c);
            i++;

            while (i < code.Length && char.IsWhiteSpace(code[i]))
                i++;

            int start = i;
            if (i < code.Length && (code[i] == '-' || code[i] == '+'))
                i++;
            while (i < code.Length && (char.IsDigit(code[i]) || code[i] == '.' || code[i] == ' '))
                i++;

            string number = code.Substring(start, i - start).Replace(" ", "");
            if (double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
            {
                words.Add(new GcodeWord(letter, value));
            }
        }

        return words;
    }

    /// <summary>Words of a line excluding line numbers (N words).</summary>
    public static IReadOnlyList<GcodeWord> ParseCommandWords(string line) =>
        ParseWords(line).Where(w => w.Letter != 'N').ToList();

    /// <summary>True for an empty or whitespace-only line.</summary>
    public static bool IsBlank(string line) => string.IsNullOrWhiteSpace(line);

    /// <summary>True for a line that contains only a comment.</summary>
    public static bool IsCommentOnly(string line) => !IsBlank(line) && StripComments(line).Length == 0;

    /// <summary>True for a program start/end marker line (<c>%</c>).</summary>
    public static bool IsPercentLine(string line) => StripComments(line) == "%";

    /// <summary>True for a program number line such as <c>O1001</c>.</summary>
    public static bool IsProgramNumberLine(string line)
    {
        var words = ParseCommandWords(line);
        return words.Count > 0 && words[0].Letter == 'O';
    }
}
