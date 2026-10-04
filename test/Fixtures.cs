using GcodeCombine;

namespace Tests;

/// <summary>
/// Builds programs shaped like Fusion 360's GRBL post output (header, one operation, end sequence).
/// </summary>
internal static class Fixtures
{
    public static string[] FusionProgram(
        string name,
        int tool,
        int rpm,
        string units = "G21",
        string[]? body = null)
    {
        body ??= new[]
        {
            "G1 Z5.08 F3175",
            "Z-2 F1066.8",
            "X20 F3175",
            "G18 G3 X10.16 Z-1.683 I0 K0.317",
        };

        var lines = new List<string>
        {
            "%",
            $"({name})",
            $"(T{tool} D=3.175 CR=0 - ZMIN=-18 - flat end mill)",
            "G90",
            "G17",
            units,
            "(When using Fusion for Personal Use, the feedrate of rapid)",
            "(moves is reduced to match the feedrate of cutting moves.)",
            "G28 G91 Z0",
            "G90",
            "",
            $"({name} Op1)",
            $"T{tool} M6",
            $"S{rpm} M3",
            "G17 G90",
            "G54",
            "G0 X10 Y10",
            "Z15.24",
        };
        lines.AddRange(body);
        lines.AddRange(new[]
        {
            "G1 Z15.24",
            "G17",
            "G28 G91 Z0",
            "G90",
            "G28 G91 X0 Y0",
            "G90",
            "M30",
            "%",
        });
        return lines.ToArray();
    }

    public static GcodeInput Input(string name, int tool, int rpm = 18000, string units = "G21") =>
        new(name, FusionProgram(name, tool, rpm, units));

    public static ToolChangeConfig DefaultConfig() => new()
    {
        Verbose = false,
        PreToolChangeCommands = new() { "G28 G91 Z0" },
    };
}
