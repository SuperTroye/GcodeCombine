namespace GcodeCombine;

/// <summary>A G-code program held in memory: a display name and its lines.</summary>
public sealed record GcodeInput(string Name, IReadOnlyList<string> Lines);

/// <summary>Units a program runs in, taken from its first G20/G21.</summary>
public enum GcodeUnits
{
    Unknown,
    Inch,
    Millimeter
}

/// <summary>What was found in one input program.</summary>
public sealed record SectionSummary(
    string Name,
    int LineCount,
    IReadOnlyList<int> Tools,
    double? MaxSpindleRpm,
    GcodeUnits Units,
    IReadOnlyList<string> WorkOffsets,
    bool HasToolChange,
    bool HasSpindleStart);

/// <summary>Merged lines plus a per-section summary and any warnings.</summary>
public sealed record MergeResult(
    IReadOnlyList<string> Lines,
    IReadOnlyList<SectionSummary> Sections,
    IReadOnlyList<string> Warnings);

/// <summary>
/// Merges G-code programs (e.g. one per tool from Fusion for Personal Use) into a single program,
/// with a tool change sequence injected between them.
/// </summary>
public class GcodeService
{
    private readonly Action<string> _logAction;

    public GcodeService(Action<string>? logAction = null)
    {
        _logAction = logAction ?? (_ => { });
    }

    /// <summary>
    /// Reads the input files, merges them and writes the result to <paramref name="outputFile"/>.
    /// </summary>
    public MergeResult MergeMultipleGCodeFiles(IReadOnlyList<string> inputFiles, string outputFile, ToolChangeConfig config)
    {
        ArgumentNullException.ThrowIfNull(inputFiles);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputFile);

        if (inputFiles.Count < 2)
            throw new ArgumentException("At least two input files are required for merging.", nameof(inputFiles));

        string outputFull = Path.GetFullPath(outputFile);
        foreach (string file in inputFiles)
        {
            if (!File.Exists(file))
                throw new FileNotFoundException($"File not found: {file}", file);

            if (string.Equals(Path.GetFullPath(file), outputFull, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"The output file is the same as input file '{file}'. Choose a different output file.");
        }

        var inputs = inputFiles
            .Select(f => new GcodeInput(Path.GetFileNameWithoutExtension(f), File.ReadAllLines(f)))
            .ToList();

        MergeResult result = Merge(inputs, config);

        File.WriteAllLines(outputFile, result.Lines);
        Log($"Merged G-code written to: {outputFile} ({result.Lines.Count} total lines)");
        return result;
    }

    /// <summary>
    /// Merges programs in memory. Throws <see cref="InvalidOperationException"/> when the merge would be unsafe.
    /// </summary>
    public MergeResult Merge(IReadOnlyList<GcodeInput> inputs, ToolChangeConfig config)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(config);

        if (inputs.Count < 2)
            throw new ArgumentException("At least two programs are required for merging.", nameof(inputs));

        var warnings = new List<string>();
        var sections = inputs.Select(Analyze).ToList();

        ValidateInputs(sections, config, warnings);

        var merged = new List<string>();

        for (int index = 0; index < inputs.Count; index++)
        {
            bool isFirst = index == 0;
            bool isLast = index == inputs.Count - 1;
            var lines = inputs[index].Lines;

            Log($"Processing file {index + 1}: {inputs[index].Name} ({lines.Count} lines)");

            // Every file except the last loses its end sequence (retract/home, M30, %).
            int lastIndex = isLast ? lines.Count - 1 : FindProgramBodyEnd(lines, inputs[index].Name);
            bool inHeader = true;
            int skipped = 0;

            for (int i = 0; i <= lastIndex; i++)
            {
                string line = lines[i];
                bool hasCode = GcodeParser.ParseCommandWords(line).Count > 0;

                // Later files: drop the program start marker and program number. Modal setup lines
                // (G90, G17, G21, ...) are kept on purpose: they put the machine back in a known state.
                if (!isFirst && inHeader && (GcodeParser.IsPercentLine(line) || GcodeParser.IsProgramNumberLine(line)))
                {
                    LogVerbose(config, $"  Skipping header line: {line}");
                    skipped++;
                    continue;
                }

                if (hasCode)
                    inHeader = false;

                if (!config.PreserveComments && GcodeParser.IsCommentOnly(line))
                {
                    skipped++;
                    continue;
                }

                if (config.SkipSpindleStop && !isLast && IsStandaloneSpindleStop(line))
                {
                    LogVerbose(config, $"  Skipping spindle stop: {line}");
                    skipped++;
                    continue;
                }

                merged.Add(line);
            }

            if (!isLast)
            {
                Log($"  Removed end sequence ({lines.Count - lastIndex - 1} lines).");
                AddToolChangeSequence(merged, config, index + 1, sections[index], sections[index + 1]);
            }

            Log($"  File {index + 1} done. Skipped {skipped} lines.");
        }

        Log("");
        Log("Summary:");
        for (int i = 0; i < sections.Count; i++)
            Log($"  {i + 1}. {Describe(sections[i])}");

        foreach (string warning in warnings)
            Log($"WARNING: {warning}");

        return new MergeResult(merged, sections, warnings);
    }

    /// <summary>One-line description of a section, e.g. "Plates: T9, S18000, mm, G54, 1200 lines".</summary>
    public static string Describe(SectionSummary s)
    {
        string tools = s.Tools.Count > 0 ? string.Join("/", s.Tools.Select(t => $"T{t}")) : "no tool";
        string rpm = s.MaxSpindleRpm is double r ? $"S{r:0}" : "no S";
        string units = s.Units switch
        {
            GcodeUnits.Inch => "inch",
            GcodeUnits.Millimeter => "mm",
            _ => "units?"
        };
        string wcs = s.WorkOffsets.Count > 0 ? string.Join("/", s.WorkOffsets) : "no WCS";
        return $"{s.Name}: {tools}, {rpm}, {units}, {wcs}, {s.LineCount} lines";
    }

    private void ValidateInputs(List<SectionSummary> sections, ToolChangeConfig config, List<string> warnings)
    {
        // Units must match, otherwise a later file would run scaled by 25.4.
        var known = sections.Where(s => s.Units != GcodeUnits.Unknown).ToList();
        if (known.Select(s => s.Units).Distinct().Count() > 1)
        {
            string detail = string.Join(", ", known.Select(s => $"{s.Name}={(s.Units == GcodeUnits.Inch ? "G20 inch" : "G21 mm")}"));
            throw new InvalidOperationException($"Files use different units ({detail}). Post them all in the same units.");
        }

        foreach (var s in sections.Where(s => s.Units == GcodeUnits.Unknown))
            warnings.Add($"'{s.Name}' has no G20/G21, so its units can't be checked.");

        for (int i = 1; i < sections.Count; i++)
        {
            var s = sections[i];

            if (s.Tools.Count == 0 && !s.HasSpindleStart && !s.HasToolChange)
                throw new InvalidOperationException(
                    $"File {i + 1} ('{s.Name}') has no tool (T), tool change (M6) or spindle start (M3/M4). Merge aborted for safety.");

            if (!config.PauseForToolChange && !s.HasToolChange)
                throw new InvalidOperationException(
                    $"File {i + 1} ('{s.Name}') has no M6, and the M0 pause is turned off, so nothing would stop the machine for the tool change. Turn the pause on.");

            var previousTool = sections[i - 1].Tools.LastOrDefault();
            var nextTool = s.Tools.FirstOrDefault();
            if (sections[i - 1].Tools.Count > 0 && s.Tools.Count > 0 && previousTool == nextTool)
                warnings.Add($"Files {i} and {i + 1} both use T{nextTool}. Some senders skip the tool change prompt (and tool length probe) when the number doesn't change. Give each tool its own number in Fusion.");
        }
    }

    private static SectionSummary Analyze(GcodeInput input)
    {
        var tools = new List<int>();
        var offsets = new List<string>();
        double? maxRpm = null;
        GcodeUnits units = GcodeUnits.Unknown;
        bool hasM6 = false;
        bool hasSpindleStart = false;

        foreach (string line in input.Lines)
        {
            foreach (var w in GcodeParser.ParseCommandWords(line))
            {
                switch (w.Letter)
                {
                    case 'T':
                        int tool = (int)w.Value;
                        if (tools.Count == 0 || tools[^1] != tool) tools.Add(tool);
                        break;
                    case 'S':
                        maxRpm = Math.Max(maxRpm ?? 0, w.Value);
                        break;
                    case 'M' when w.Is('M', 6):
                        hasM6 = true;
                        break;
                    case 'M' when w.Is('M', 3) || w.Is('M', 4):
                        hasSpindleStart = true;
                        break;
                    case 'G' when units == GcodeUnits.Unknown && w.Is('G', 20):
                        units = GcodeUnits.Inch;
                        break;
                    case 'G' when units == GcodeUnits.Unknown && w.Is('G', 21):
                        units = GcodeUnits.Millimeter;
                        break;
                    case 'G' when w.Value >= 54 && w.Value <= 59:
                        string wcs = $"G{w.Value:0.#}";
                        if (!offsets.Contains(wcs)) offsets.Add(wcs);
                        break;
                }
            }
        }

        return new SectionSummary(input.Name, input.Lines.Count, tools, maxRpm, units, offsets, hasM6, hasSpindleStart);
    }

    /// <summary>
    /// Finds the last line of the program body, i.e. the line before the end sequence
    /// (retract/home moves, spindle/coolant off, M30, %).
    /// </summary>
    private static int FindProgramBodyEnd(IReadOnlyList<string> lines, string name)
    {
        for (int i = lines.Count - 1; i >= 0; i--)
        {
            string line = lines[i];

            if (GcodeParser.IsBlank(line) || GcodeParser.IsCommentOnly(line) || GcodeParser.IsPercentLine(line))
                continue;

            if (IsEndSequenceLine(GcodeParser.ParseCommandWords(line)))
                continue;

            return i;
        }

        throw new InvalidOperationException($"Couldn't find any toolpath in '{name}' before its end sequence. Merge aborted for safety.");
    }

    private static readonly (char Letter, int Value)[] EndSequenceOnlyWords =
    {
        ('M', 2), ('M', 30), ('M', 5), ('M', 9), ('G', 90), ('G', 91)
    };

    private static bool IsEndSequenceLine(IReadOnlyList<GcodeWord> words)
    {
        if (words.Count == 0)
            return false;

        // Return-to-home / machine-coordinate retracts (G28 G91 Z0, G28 G91 X0 Y0, G53 G0 Z0, G30).
        if (words.Any(w => w.Is('G', 28) || w.Is('G', 30) || w.Is('G', 53)))
            return true;

        // Lines made only of program end / spindle off / coolant off / distance mode words.
        // Plane (G17/G18/G19) is deliberately not here, so a trailing G17 after a G18 arc is kept.
        return words.All(w => EndSequenceOnlyWords.Any(e => w.Is(e.Letter, e.Value)));
    }

    private static bool IsStandaloneSpindleStop(string line)
    {
        var words = GcodeParser.ParseCommandWords(line);
        return words.Count > 0 && words.All(w => w.Is('M', 5));
    }

    private static void AddToolChangeSequence(List<string> merged, ToolChangeConfig config, int changeNumber,
        SectionSummary from, SectionSummary to)
    {
        string fromTool = from.Tools.Count > 0 ? $"T{from.Tools[^1]}" : "?";
        string toTool = to.Tools.Count > 0 ? $"T{to.Tools[0]}" : "?";

        merged.Add("");
        merged.Add("(========================================)");
        merged.Add($"(TOOL CHANGE {changeNumber}: {fromTool} to {toTool} for {SafeComment(to.Name)})");
        merged.Add("(========================================)");

        // Always stop the spindle, whatever the user configured.
        merged.Add("M5");

        merged.AddRange(config.PreToolChangeCommands);

        // Pre commands usually include "G28 G91 Z0"; make sure we never sit in incremental mode.
        merged.Add("G90");

        // LinuxCNC shows (MSG, ...) to the operator; GRBL treats it as an ordinary comment.
        merged.Add($"(MSG, Change to {toTool} for {SafeComment(to.Name)})");

        if (config.PauseForToolChange)
            merged.Add($"M0 (Change to {toTool} for {SafeComment(to.Name)}, then resume)");

        merged.AddRange(config.PostToolChangeCommands);

        merged.Add("(========================================)");
        merged.Add("");
    }

    /// <summary>GRBL doesn't allow nested parentheses in comments.</summary>
    private static string SafeComment(string text) => text.Replace("(", "").Replace(")", "");

    private void Log(string message) => _logAction(message);

    private void LogVerbose(ToolChangeConfig config, string message)
    {
        if (config.Verbose)
            _logAction(message);
    }
}
