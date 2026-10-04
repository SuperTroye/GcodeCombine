namespace GcodeCombine;

/// <summary>
/// Tool change defaults for a kind of machine controller. Selecting one fills in the settings,
/// which can still be edited afterwards.
/// </summary>
public sealed record MachinePreset(
    string Name,
    bool PauseForToolChange,
    IReadOnlyList<string> PreToolChangeCommands,
    IReadOnlyList<string> PostToolChangeCommands)
{
    /// <summary>
    /// GRBL with a sender such as Carbide Motion. Retracts with G28 and pauses with M0,
    /// so the job stops even if the sender doesn't act on M6.
    /// </summary>
    public static MachinePreset Grbl { get; } = new(
        "GRBL",
        PauseForToolChange: true,
        PreToolChangeCommands: new[] { "G28 G91 Z0 (Retract Z to the G28 height)" },
        PostToolChangeCommands: Array.Empty<string>());

    /// <summary>
    /// LinuxCNC. M6 already stops and prompts for the tool, so there's no extra M0 pause.
    /// Retracts to machine Z0 with G53; change it if Z0 isn't fully retracted on your machine.
    /// </summary>
    public static MachinePreset LinuxCnc { get; } = new(
        "LinuxCNC",
        PauseForToolChange: false,
        PreToolChangeCommands: new[] { "G53 G0 Z0 (Machine Z0 - change if that isn't fully retracted)" },
        PostToolChangeCommands: Array.Empty<string>());

    public static IReadOnlyList<MachinePreset> All { get; } = new[] { Grbl, LinuxCnc };

    /// <summary>Copies this preset's settings onto <paramref name="config"/>.</summary>
    public void ApplyTo(ToolChangeConfig config)
    {
        config.PauseForToolChange = PauseForToolChange;
        config.PreToolChangeCommands = PreToolChangeCommands.ToList();
        config.PostToolChangeCommands = PostToolChangeCommands.ToList();
    }

    public override string ToString() => Name;
}
