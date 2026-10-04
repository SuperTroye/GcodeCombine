using GcodeCombine;

namespace Tests;

public class GcodeServiceTests
{
    private readonly List<string> _log = new();
    private readonly GcodeService _service;

    public GcodeServiceTests()
    {
        _service = new GcodeService(_log.Add);
    }

    private MergeResult MergeTwo(ToolChangeConfig? config = null) =>
        _service.Merge(new[] { Fixtures.Input("Plates", 1), Fixtures.Input("Chamfer", 2, 15000) },
            config ?? Fixtures.DefaultConfig());

    private static int IndexOf(IReadOnlyList<string> lines, string line, int start = 0)
    {
        for (int i = start; i < lines.Count; i++)
            if (lines[i] == line) return i;
        return -1;
    }

    private static int Count(IReadOnlyList<string> lines, string line) => lines.Count(l => l == line);

    // ---------- Tool change sequence ----------

    [Fact]
    public void Merge_InsertsSpindleStopRetractG90AndPauseInOrder()
    {
        var lines = MergeTwo().Lines;

        int m5 = IndexOf(lines, "M5");
        int retract = IndexOf(lines, "G28 G91 Z0", m5);
        int g90 = IndexOf(lines, "G90", retract);
        int pause = lines.ToList().FindIndex(l => l.StartsWith("M0 "));
        int nextToolChange = IndexOf(lines, "T2 M6");

        Assert.True(m5 > 0, "M5 missing");
        Assert.True(m5 < retract && retract < g90 && g90 < pause && pause < nextToolChange,
            $"Unexpected order: M5={m5} retract={retract} G90={g90} M0={pause} T2 M6={nextToolChange}");
    }

    [Fact]
    public void Merge_StopsSpindleEvenWhenNoPreCommandsAreConfigured()
    {
        var config = Fixtures.DefaultConfig();
        config.PreToolChangeCommands.Clear();

        var lines = MergeTwo(config).Lines;

        int firstSpindleStart = IndexOf(lines, "S18000 M3");
        int m5 = IndexOf(lines, "M5");
        int secondSpindleStart = IndexOf(lines, "S15000 M3");
        Assert.InRange(m5, firstSpindleStart + 1, secondSpindleStart - 1);
    }

    [Fact]
    public void Merge_PauseNamesTheNextToolAndFile()
    {
        var lines = MergeTwo().Lines;

        Assert.Contains("M0 (Change to T2 for Chamfer, then resume)", lines);
    }

    [Fact]
    public void Merge_PauseDisabled_OmitsM0WhenNextFileHasM6()
    {
        var config = Fixtures.DefaultConfig();
        config.PauseForToolChange = false;

        var lines = MergeTwo(config).Lines;

        Assert.DoesNotContain(lines, l => l.StartsWith("M0"));
    }

    [Fact]
    public void Merge_PauseDisabled_ThrowsWhenNextFileHasNoM6()
    {
        var config = Fixtures.DefaultConfig();
        config.PauseForToolChange = false;
        var second = Fixtures.FusionProgram("Chamfer", 2, 15000).Where(l => l != "T2 M6").ToArray();

        var ex = Assert.Throws<InvalidOperationException>(() =>
            _service.Merge(new[] { Fixtures.Input("Plates", 1), new GcodeInput("Chamfer", second) }, config));
        Assert.Contains("M6", ex.Message);
    }

    [Fact]
    public void Merge_PostCommandsComeAfterThePause()
    {
        var config = Fixtures.DefaultConfig();
        config.PostToolChangeCommands.Add("G0 Z25");

        var lines = MergeTwo(config).Lines.ToList();

        int pause = lines.FindIndex(l => l.StartsWith("M0 "));
        int post = lines.IndexOf("G0 Z25");
        Assert.True(post > pause);
    }

    [Fact]
    public void Merge_ToolChangeCommentHasNoNestedParentheses()
    {
        var inputs = new[]
        {
            Fixtures.Input("Plates", 1),
            new GcodeInput("Chamfer (v2)", Fixtures.FusionProgram("Chamfer", 2, 15000)),
        };

        var lines = _service.Merge(inputs, Fixtures.DefaultConfig()).Lines;

        Assert.Contains("M0 (Change to T2 for Chamfer v2, then resume)", lines);
    }

    [Fact]
    public void Merge_AddsOperatorMessageJustBeforePause()
    {
        var lines = MergeTwo().Lines.ToList();

        int msg = lines.IndexOf("(MSG, Change to T2 for Chamfer)");
        int pause = lines.FindIndex(l => l.StartsWith("M0 "));
        Assert.True(msg >= 0, "MSG line missing");
        Assert.Equal(pause - 1, msg);
    }

    [Fact]
    public void Merge_AddsOperatorMessageWhenPauseDisabled()
    {
        var config = Fixtures.DefaultConfig();
        config.PauseForToolChange = false;

        var lines = MergeTwo(config).Lines;

        Assert.Contains("(MSG, Change to T2 for Chamfer)", lines);
    }

    // ---------- Headers and footers ----------

    [Fact]
    public void Merge_RemovesEndSequenceOfFirstFile()
    {
        var lines = MergeTwo().Lines;

        Assert.Equal(1, Count(lines, "M30"));
        Assert.Equal(lines.Count - 2, IndexOf(lines, "M30"));
        Assert.Equal(1, Count(lines, "G28 G91 X0 Y0"));
    }

    [Fact]
    public void Merge_KeepsEndSequenceOfLastFile()
    {
        var lines = MergeTwo().Lines;

        Assert.Equal("%", lines[^1]);
        Assert.Equal("M30", lines[^2]);
        Assert.Equal("G28 G91 X0 Y0", lines[^4]);
    }

    [Fact]
    public void Merge_HasExactlyOneStartAndOneEndPercent()
    {
        var lines = MergeTwo().Lines;

        Assert.Equal(2, Count(lines, "%"));
        Assert.Equal("%", lines[0]);
        Assert.Equal("%", lines[^1]);
    }

    [Fact]
    public void Merge_KeepsModalSetupLinesOfLaterFiles()
    {
        // Regression: the G90 after the second file's "G28 G91 Z0" used to be dropped,
        // leaving the machine in incremental mode at the start of the next file.
        var lines = MergeTwo().Lines;

        int secondHeaderStart = IndexOf(lines, "(Chamfer)");
        int retract = IndexOf(lines, "G28 G91 Z0", secondHeaderStart);
        Assert.Equal("G90", lines[retract + 1]);
        Assert.Contains("G21", lines.Skip(secondHeaderStart));
        Assert.Contains("G17", lines.Skip(secondHeaderStart));
    }

    [Fact]
    public void Merge_KeepsPlaneResetAfterArcInFirstFile()
    {
        // Fusion ends with a G18 arc followed by "G17"; the G17 must survive footer removal.
        var lines = MergeTwo().Lines;

        int m5 = IndexOf(lines, "M5");
        Assert.Contains("G17", lines.Take(m5).TakeLast(6));
    }

    [Fact]
    public void Merge_DropsProgramNumberFromLaterFiles()
    {
        var second = Fixtures.FusionProgram("Chamfer", 2, 15000).ToList();
        second.Insert(1, "O1002");

        var lines = _service.Merge(
            new[] { Fixtures.Input("Plates", 1), new GcodeInput("Chamfer", second) },
            Fixtures.DefaultConfig()).Lines;

        Assert.DoesNotContain("O1002", lines);
    }

    [Fact]
    public void Merge_DetectsFooterWithLineNumbers()
    {
        var first = new[]
        {
            "N10 G90 G21", "N20 T1 M6", "N30 S18000 M3", "N40 G0 X0 Y0", "N50 G1 Z-1 F500",
            "N60 M5", "N70 G28 G91 Z0", "N80 G90", "N90 M30",
        };

        var lines = _service.Merge(new[] { new GcodeInput("Numbered", first), Fixtures.Input("Chamfer", 2) },
            Fixtures.DefaultConfig()).Lines;

        Assert.DoesNotContain("N90 M30", lines);
        Assert.DoesNotContain("N70 G28 G91 Z0", lines);
        Assert.Contains("N50 G1 Z-1 F500", lines);
    }

    [Fact]
    public void Merge_FirstFileWithNoToolpath_Throws()
    {
        var first = new[] { "%", "G28 G91 Z0", "G90", "M30", "%" };

        var ex = Assert.Throws<InvalidOperationException>(() =>
            _service.Merge(new[] { new GcodeInput("Empty", first), Fixtures.Input("Chamfer", 2) }, Fixtures.DefaultConfig()));
        Assert.Contains("Empty", ex.Message);
    }

    // ---------- Options ----------

    [Fact]
    public void Merge_SkipSpindleStop_RemovesStandaloneM5FromEarlierFiles()
    {
        var first = Fixtures.FusionProgram("Plates", 1, 18000, body: new[] { "G1 Z-1 F500", "M5", "G4 P2", "M3 S18000", "X5" });

        var lines = _service.Merge(new[] { new GcodeInput("Plates", first), Fixtures.Input("Chamfer", 2) },
            Fixtures.DefaultConfig()).Lines;

        // Only the injected M5 remains.
        Assert.Equal(1, Count(lines, "M5"));
    }

    [Fact]
    public void Merge_SkipSpindleStopOff_KeepsM5()
    {
        var config = Fixtures.DefaultConfig();
        config.SkipSpindleStop = false;
        var first = Fixtures.FusionProgram("Plates", 1, 18000, body: new[] { "G1 Z-1 F500", "M5", "M3 S18000", "X5" });

        var lines = _service.Merge(new[] { new GcodeInput("Plates", first), Fixtures.Input("Chamfer", 2) }, config).Lines;

        Assert.Equal(2, Count(lines, "M5"));
    }

    [Fact]
    public void Merge_PreserveCommentsOff_DropsCommentOnlyLinesButKeepsCode()
    {
        var config = Fixtures.DefaultConfig();
        config.PreserveComments = false;

        var lines = MergeTwo(config).Lines;

        Assert.DoesNotContain("(Plates Op1)", lines);
        Assert.DoesNotContain("(Chamfer Op1)", lines);
        Assert.Contains("T2 M6", lines);
    }

    [Fact]
    public void Merge_PreserveCommentsOn_KeepsComments()
    {
        var lines = MergeTwo().Lines;

        Assert.Contains("(Plates Op1)", lines);
        Assert.Contains("(Chamfer Op1)", lines);
    }

    // ---------- Validation ----------

    [Fact]
    public void Merge_UnitsMismatch_Throws()
    {
        var inputs = new[] { Fixtures.Input("Plates", 1, units: "G20"), Fixtures.Input("Chamfer", 2, units: "G21") };

        var ex = Assert.Throws<InvalidOperationException>(() => _service.Merge(inputs, Fixtures.DefaultConfig()));
        Assert.Contains("units", ex.Message);
    }

    [Fact]
    public void Merge_MissingUnits_Warns()
    {
        var second = Fixtures.FusionProgram("Chamfer", 2, 15000).Where(l => l != "G21").ToArray();

        var result = _service.Merge(new[] { Fixtures.Input("Plates", 1), new GcodeInput("Chamfer", second) },
            Fixtures.DefaultConfig());

        Assert.Contains(result.Warnings, w => w.Contains("Chamfer") && w.Contains("G20/G21"));
    }

    [Fact]
    public void Merge_SameToolNumber_Warns()
    {
        var result = _service.Merge(new[] { Fixtures.Input("Plates", 9), Fixtures.Input("Chamfer", 9) },
            Fixtures.DefaultConfig());

        Assert.Contains(result.Warnings, w => w.Contains("T9"));
    }

    [Fact]
    public void Merge_DifferentToolNumbers_NoWarnings()
    {
        Assert.Empty(MergeTwo().Warnings);
    }

    [Fact]
    public void Merge_LaterFileWithoutToolOrSpindle_Throws()
    {
        var second = new[] { "G90", "G21", "G0 X0 Y0", "G1 Z-1 F500" };

        Assert.Throws<InvalidOperationException>(() =>
            _service.Merge(new[] { Fixtures.Input("Plates", 1), new GcodeInput("Bare", second) }, Fixtures.DefaultConfig()));
    }

    [Fact]
    public void Merge_FewerThanTwoInputs_Throws()
    {
        Assert.Throws<ArgumentException>(() =>
            _service.Merge(new[] { Fixtures.Input("Plates", 1) }, Fixtures.DefaultConfig()));
    }

    // ---------- Three or more files ----------

    [Fact]
    public void Merge_ThreeFiles_InsertsTwoToolChangesAndOneProgramEnd()
    {
        var inputs = new[] { Fixtures.Input("Rough", 1), Fixtures.Input("Finish", 2), Fixtures.Input("Chamfer", 3) };

        var result = _service.Merge(inputs, Fixtures.DefaultConfig());

        Assert.Equal(2, result.Lines.Count(l => l.StartsWith("M0 ")));
        Assert.Equal(1, Count(result.Lines, "M30"));
        Assert.Contains("(TOOL CHANGE 1: T1 to T2 for Finish)", result.Lines);
        Assert.Contains("(TOOL CHANGE 2: T2 to T3 for Chamfer)", result.Lines);
    }

    // ---------- Summary ----------

    [Fact]
    public void Merge_SummarisesEachSection()
    {
        var result = MergeTwo();

        var first = result.Sections[0];
        Assert.Equal(new[] { 1 }, first.Tools);
        Assert.Equal(18000, first.MaxSpindleRpm);
        Assert.Equal(GcodeUnits.Millimeter, first.Units);
        Assert.Equal(new[] { "G54" }, first.WorkOffsets);
        Assert.Equal("Plates: T1, S18000, mm, G54, " + first.LineCount + " lines", GcodeService.Describe(first));
    }

    [Fact]
    public void Merge_VerboseOff_DoesNotLogSkippedLines()
    {
        MergeTwo();

        Assert.DoesNotContain(_log, l => l.Contains("Skipping"));
    }

    [Fact]
    public void Merge_VerboseOn_LogsSkippedLines()
    {
        var config = Fixtures.DefaultConfig();
        config.Verbose = true;

        MergeTwo(config);

        Assert.Contains(_log, l => l.Contains("Skipping header line"));
    }
}
