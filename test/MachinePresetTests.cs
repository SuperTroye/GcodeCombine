using GcodeCombine;

namespace Tests;

public class MachinePresetTests
{
    private static MergeResult MergeWith(MachinePreset preset)
    {
        var config = new ToolChangeConfig { Verbose = false };
        preset.ApplyTo(config);
        return new GcodeService().Merge(new[] { Fixtures.Input("Plates", 1), Fixtures.Input("Chamfer", 2) }, config);
    }

    [Fact]
    public void Grbl_PausesAndRetractsWithG28()
    {
        var lines = MergeWith(MachinePreset.Grbl).Lines;

        Assert.Contains(lines, l => l.StartsWith("M0 "));
        Assert.Contains("G28 G91 Z0 (Retract Z to the G28 height)", lines);
    }

    [Fact]
    public void LinuxCnc_NoM0AndRetractsWithG53()
    {
        var lines = MergeWith(MachinePreset.LinuxCnc).Lines;

        Assert.DoesNotContain(lines, l => l.StartsWith("M0"));
        Assert.Contains(lines, l => l.StartsWith("G53 G0 Z0"));
    }

    [Fact]
    public void LinuxCnc_StillRefusesFilesWithoutM6()
    {
        var config = new ToolChangeConfig { Verbose = false };
        MachinePreset.LinuxCnc.ApplyTo(config);
        var second = Fixtures.FusionProgram("Chamfer", 2, 15000).Where(l => l != "T2 M6").ToArray();

        Assert.Throws<InvalidOperationException>(() =>
            new GcodeService().Merge(new[] { Fixtures.Input("Plates", 1), new GcodeInput("Chamfer", second) }, config));
    }

    [Fact]
    public void ApplyTo_CopiesListsSoEditingConfigDoesNotChangePreset()
    {
        var config = new ToolChangeConfig();
        MachinePreset.Grbl.ApplyTo(config);

        config.PreToolChangeCommands.Add("G0 X0");

        Assert.Single(MachinePreset.Grbl.PreToolChangeCommands);
    }

    [Fact]
    public void All_ListsGrblFirst()
    {
        Assert.Equal(new[] { MachinePreset.Grbl, MachinePreset.LinuxCnc }, MachinePreset.All);
        Assert.Equal("LinuxCNC", MachinePreset.LinuxCnc.ToString());
    }
}
