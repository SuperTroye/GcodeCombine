namespace GcodeCombine;

/// <summary>
/// Settings for how G-code files are merged and what goes into the injected tool change.
/// </summary>
/// <remarks>
/// The injected tool change is always:
/// <c>M5</c>, <see cref="PreToolChangeCommands"/>, <c>G90</c>, <c>(MSG, ...)</c>, <c>M0</c> (if <see cref="PauseForToolChange"/>),
/// <see cref="PostToolChangeCommands"/>.
/// </remarks>
public class ToolChangeConfig
{
    /// <summary>Log every skipped line, not just the summary.</summary>
    public bool Verbose { get; set; } = true;

    /// <summary>Commands run after the spindle stops and before the pause, e.g. a Z retract.</summary>
    public List<string> PreToolChangeCommands { get; set; } = new();

    /// <summary>Commands run after the pause, before the next file starts.</summary>
    public List<string> PostToolChangeCommands { get; set; } = new();

    /// <summary>
    /// Insert an M0 pause for the tool change. When off, every file after the first must contain M6
    /// (so the sender, e.g. Carbide Motion, prompts for the change) or the merge is refused.
    /// </summary>
    public bool PauseForToolChange { get; set; } = true;

    /// <summary>
    /// Remove lines that contain only M5 from every file except the last. The injected tool change
    /// always stops the spindle anyway.
    /// </summary>
    public bool SkipSpindleStop { get; set; } = true;

    /// <summary>Keep comment-only lines. When false they are removed from all files.</summary>
    public bool PreserveComments { get; set; } = true;
}
