using GcodeCombine;

namespace Tests;

public sealed class GcodeServiceFileTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("GcodeCombineTests").FullName;
    private readonly GcodeService _service = new();

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private string WriteProgram(string name, int tool)
    {
        string path = Path.Combine(_dir, name + ".nc");
        File.WriteAllLines(path, Fixtures.FusionProgram(name, tool, 18000));
        return path;
    }

    [Fact]
    public void MergeFiles_WritesOutputFile()
    {
        string a = WriteProgram("Plates", 1);
        string b = WriteProgram("Chamfer", 2);
        string output = Path.Combine(_dir, "combined.nc");

        var result = _service.MergeMultipleGCodeFiles(new[] { a, b }, output, Fixtures.DefaultConfig());

        Assert.Equal(result.Lines, File.ReadAllLines(output));
    }

    [Fact]
    public void MergeFiles_UsesFileNamesAsSectionNames()
    {
        string a = WriteProgram("Plates", 1);
        string b = WriteProgram("Chamfer", 2);

        var result = _service.MergeMultipleGCodeFiles(new[] { a, b }, Path.Combine(_dir, "out.nc"), Fixtures.DefaultConfig());

        Assert.Equal(new[] { "Plates", "Chamfer" }, result.Sections.Select(s => s.Name));
    }

    [Fact]
    public void MergeFiles_OutputSameAsInput_ThrowsAndLeavesInputUntouched()
    {
        string a = WriteProgram("Plates", 1);
        string b = WriteProgram("Chamfer", 2);
        var before = File.ReadAllText(a);

        Assert.Throws<InvalidOperationException>(() =>
            _service.MergeMultipleGCodeFiles(new[] { a, b }, a, Fixtures.DefaultConfig()));
        Assert.Equal(before, File.ReadAllText(a));
    }

    [Fact]
    public void MergeFiles_MissingInput_Throws()
    {
        string a = WriteProgram("Plates", 1);

        Assert.Throws<FileNotFoundException>(() =>
            _service.MergeMultipleGCodeFiles(new[] { a, Path.Combine(_dir, "missing.nc") },
                Path.Combine(_dir, "out.nc"), Fixtures.DefaultConfig()));
    }

    [Fact]
    public void MergeFiles_FailedMerge_DoesNotWriteOutput()
    {
        string a = WriteProgram("Plates", 1);
        string b = Path.Combine(_dir, "inch.nc");
        File.WriteAllLines(b, Fixtures.FusionProgram("Inch", 2, 18000, units: "G20"));
        string output = Path.Combine(_dir, "out.nc");

        Assert.Throws<InvalidOperationException>(() =>
            _service.MergeMultipleGCodeFiles(new[] { a, b }, output, Fixtures.DefaultConfig()));
        Assert.False(File.Exists(output));
    }
}
