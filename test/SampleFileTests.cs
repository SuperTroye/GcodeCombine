using GcodeCombine;

namespace Tests;

/// <summary>
/// Merges the real Fusion 360 GRBL output in src/sample (copied to Samples/ in the test output).
/// </summary>
public class SampleFileTests
{
    private static readonly string SamplesDir = Path.Combine(AppContext.BaseDirectory, "Samples");

    private static GcodeInput Load(string name) =>
        new(name, File.ReadAllLines(Path.Combine(SamplesDir, name + ".nc")));

    private static MergeResult MergePlatesThenChamfer() =>
        new GcodeService().Merge(new[] { Load("Plates"), Load("Chamfer") }, Fixtures.DefaultConfig());

    [Fact]
    public void Samples_MergeWithOneProgramEndAndOnePause()
    {
        var lines = MergePlatesThenChamfer().Lines;

        Assert.Equal(1, lines.Count(l => l == "M30"));
        Assert.Equal(1, lines.Count(l => l.StartsWith("M0 ")));
        Assert.Equal("%", lines[0]);
        Assert.Equal("%", lines[^1]);
    }

    [Fact]
    public void Samples_KeepAllToolpathLines()
    {
        var plates = Load("Plates").Lines;
        var chamfer = Load("Chamfer").Lines;

        var lines = MergePlatesThenChamfer().Lines;

        // Every feed move from both files survives the merge, in order.
        var expected = plates.Concat(chamfer).Where(l => l.StartsWith("G1 ") || l.StartsWith("G2 ") || l.StartsWith("G3 ")).ToList();
        var actual = lines.Where(l => l.StartsWith("G1 ") || l.StartsWith("G2 ") || l.StartsWith("G3 ")).ToList();
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void Samples_SecondFileStartsInAbsoluteInchMode()
    {
        var lines = MergePlatesThenChamfer().Lines;

        int header = lines.ToList().IndexOf("(Chamfer)");
        int toolChange = lines.ToList().IndexOf("T9 M6", header);
        var setup = lines.Skip(header).Take(toolChange - header).ToList();

        Assert.Contains("G20", setup);
        Assert.Equal("G90", setup[setup.LastIndexOf("G28 G91 Z0") + 1]);
    }

    [Fact]
    public void Samples_SummaryAndSameToolWarning()
    {
        var result = MergePlatesThenChamfer();

        Assert.All(result.Sections, s => Assert.Equal(GcodeUnits.Inch, s.Units));
        Assert.Equal(new[] { 9 }, result.Sections[0].Tools);
        Assert.Equal(new[] { 9 }, result.Sections[1].Tools);
        Assert.Contains(result.Warnings, w => w.Contains("T9"));
    }
}
