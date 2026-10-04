using System.Collections.ObjectModel;
using System.Text;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace GcodeCombine;

public partial class MainWindow : Window
{
    private static readonly FilePickerFileType GcodeFiles = new("G-code files")
    {
        Patterns = new[] { "*.nc", "*.gcode", "*.ngc", "*.tap" }
    };

    private static readonly FilePickerFileType NcFiles = new("NC files")
    {
        Patterns = new[] { "*.nc" }
    };

    private readonly ObservableCollection<string> _files = new();
    private readonly StringBuilder _log = new();
    private readonly GcodeService _gcodeService;

    // The output path we last generated. While the output box still holds exactly this,
    // the name follows the file list and we ask before overwriting an existing file.
    // (Avalonia raises TextChanged after a delay, so a flag set around the assignment doesn't work.)
    private string? _generatedOutput;

    private bool OutputIsGenerated => _generatedOutput is not null && OutputBox.Text == _generatedOutput;

    public MainWindow()
    {
        InitializeComponent();

        _gcodeService = new GcodeService(LogMessage);
        FilesList.ItemsSource = _files;

        DragDrop.AddDragOverHandler(FilesList, OnFilesDragOver);
        DragDrop.AddDropHandler(FilesList, OnFilesDrop);

        PresetBox.ItemsSource = MachinePreset.All;
        PresetBox.SelectedIndex = 0; // fills in the tool change settings

        UpdateButtonStates();
    }

    #region Machine preset

    private void OnPresetChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (PresetBox.SelectedItem is not MachinePreset preset)
            return;

        PauseCheck.IsChecked = preset.PauseForToolChange;
        PreBox.Text = string.Join(Environment.NewLine, preset.PreToolChangeCommands);
        PostBox.Text = string.Join(Environment.NewLine, preset.PostToolChangeCommands);
    }

    #endregion

    // Avalonia 12 recommends TopLevel.GetTopLevel over treating the window itself as the top level.
    private IStorageProvider Storage =>
        TopLevel.GetTopLevel(this)?.StorageProvider ?? throw new InvalidOperationException("No storage provider available.");

    #region File list

    private async void OnAddFiles(object? sender, RoutedEventArgs e)
    {
        var picked = await Storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Add G-code files",
            AllowMultiple = true,
            FileTypeFilter = new[] { GcodeFiles, FilePickerFileTypes.All }
        });

        await AddFilesAsync(picked.Select(f => f.TryGetLocalPath()).OfType<string>());
    }

    private void OnRemoveFile(object? sender, RoutedEventArgs e)
    {
        int index = FilesList.SelectedIndex;
        if (index < 0)
            return;

        _files.RemoveAt(index);
        if (_files.Count > 0)
            FilesList.SelectedIndex = Math.Min(index, _files.Count - 1);

        OnFileListChanged();
    }

    private void OnMoveUp(object? sender, RoutedEventArgs e) => MoveSelected(-1);

    private void OnMoveDown(object? sender, RoutedEventArgs e) => MoveSelected(+1);

    private void OnFilesSelectionChanged(object? sender, SelectionChangedEventArgs e) => UpdateButtonStates();

    private void OnFilesDragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = e.DataTransfer.Formats.Contains(DataFormat.File) ? DragDropEffects.Copy : DragDropEffects.None;
    }

    private async void OnFilesDrop(object? sender, DragEventArgs e)
    {
        var items = e.DataTransfer.TryGetFiles();
        if (items is null)
            return;

        await AddFilesAsync(items
            .Select(i => i.TryGetLocalPath())
            .OfType<string>()
            .Where(p => File.Exists(p)));
    }

    private async Task AddFilesAsync(IEnumerable<string> paths)
    {
        var duplicates = new List<string>();

        foreach (string path in paths)
        {
            string full = Path.GetFullPath(path);
            if (_files.Any(f => string.Equals(f, full, StringComparison.OrdinalIgnoreCase)))
            {
                duplicates.Add(Path.GetFileName(full));
                continue;
            }

            _files.Add(full);
        }

        OnFileListChanged();

        if (duplicates.Count > 0)
        {
            await MessageDialog.ShowAsync(this, "Duplicate File",
                "Already in the list:" + Environment.NewLine + string.Join(Environment.NewLine, duplicates));
        }
    }

    private void MoveSelected(int direction)
    {
        int index = FilesList.SelectedIndex;
        int target = index + direction;
        if (index < 0 || target < 0 || target >= _files.Count)
            return;

        _files.Move(index, target);
        FilesList.SelectedIndex = target;

        OnFileListChanged();
    }

    private void OnFileListChanged()
    {
        UpdateButtonStates();

        if (OutputIsGenerated || string.IsNullOrWhiteSpace(OutputBox.Text))
            GenerateDefaultOutputFilename();
    }

    private void UpdateButtonStates()
    {
        int index = FilesList.SelectedIndex;

        RemoveButton.IsEnabled = index >= 0;
        MoveUpButton.IsEnabled = index > 0;
        MoveDownButton.IsEnabled = index >= 0 && index < _files.Count - 1;
        MergeButton.IsEnabled = _files.Count >= 2;
    }

    #endregion

    #region Output file

    private async void OnBrowseOutput(object? sender, RoutedEventArgs e)
    {
        string? current = OutputBox.Text;
        IStorageFolder? startFolder = null;
        string? dir = string.IsNullOrWhiteSpace(current) ? null : Path.GetDirectoryName(current);
        if (dir is not null && Directory.Exists(dir))
            startFolder = await Storage.TryGetFolderFromPathAsync(dir);

        var file = await Storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save combined G-code",
            SuggestedFileName = string.IsNullOrWhiteSpace(current) ? "combined.nc" : Path.GetFileName(current),
            SuggestedStartLocation = startFolder,
            DefaultExtension = "nc",
            FileTypeChoices = new[] { NcFiles, FilePickerFileTypes.All },
            ShowOverwritePrompt = true
        });

        string? path = file?.TryGetLocalPath();
        if (path is not null)
            OutputBox.Text = path; // differs from the generated name, so it stops following the list
    }

    /// <summary>Sets the output path to combined_[File1]_[File2].nc next to the first file.</summary>
    private void GenerateDefaultOutputFilename()
    {
        if (_files.Count < 2)
        {
            if (OutputIsGenerated)
                OutputBox.Text = "";
            _generatedOutput = null;
            return;
        }

        string outputDir = Path.GetDirectoryName(_files[0])
                           ?? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

        string namePart = string.Join("_", _files.Take(2).Select(f => Path.GetFileNameWithoutExtension(f)));
        _generatedOutput = Path.Combine(outputDir, $"combined_{namePart}.nc");
        OutputBox.Text = _generatedOutput;
    }

    #endregion

    #region Merge

    private async void OnMerge(object? sender, RoutedEventArgs e)
    {
        if (_files.Count < 2)
        {
            await MessageDialog.ShowAsync(this, "Validation Error", "Please add at least two G-code files.");
            return;
        }

        string output = (OutputBox.Text ?? "").Trim();
        if (output.Length == 0)
        {
            await MessageDialog.ShowAsync(this, "Validation Error", "Please choose an output file.");
            return;
        }

        // The save picker already asked about overwriting; a generated name hasn't.
        if (OutputIsGenerated && File.Exists(output))
        {
            bool overwrite = await MessageDialog.ShowAsync(this, "Confirm Overwrite",
                $"{Path.GetFileName(output)} already exists. Overwrite it?", yesNo: true);
            if (!overwrite)
                return;
        }

        ClearLog();
        LogMessage($"Starting G-code merge of {_files.Count} files...");

        try
        {
            var config = new ToolChangeConfig
            {
                Verbose = VerboseCheck.IsChecked == true,
                SkipSpindleStop = SkipSpindleStopCheck.IsChecked == true,
                PreserveComments = PreserveCommentsCheck.IsChecked == true,
                PauseForToolChange = PauseCheck.IsChecked == true,
                PreToolChangeCommands = ParseCommands(PreBox.Text),
                PostToolChangeCommands = ParseCommands(PostBox.Text)
            };

            MergeResult result = _gcodeService.MergeMultipleGCodeFiles(_files.ToList(), output, config);

            LogMessage("");
            LogMessage($"Done. Combined G-code saved to: {output}");

            if (result.Warnings.Count > 0)
            {
                await MessageDialog.ShowAsync(this, "Merge Completed",
                    "Merge completed with warnings:" + Environment.NewLine + Environment.NewLine +
                    string.Join(Environment.NewLine + Environment.NewLine, result.Warnings));
            }
            else
            {
                await MessageDialog.ShowAsync(this, "Success", "Merge completed successfully!");
            }
        }
        catch (Exception ex)
        {
            LogMessage($"ERROR: {ex.Message}");
            await MessageDialog.ShowAsync(this, "Error",
                "The merge was not written:" + Environment.NewLine + Environment.NewLine + ex.Message);
        }
    }

    private void OnClear(object? sender, RoutedEventArgs e)
    {
        _files.Clear();
        _generatedOutput = null;
        OutputBox.Text = "";
        ClearLog();
        UpdateButtonStates();
    }

    private static List<string> ParseCommands(string? text) =>
        (text ?? "")
            .Split(new[] { "\r\n", "\n" }, StringSplitOptions.None)
            .Select(line => line.Trim())
            .Where(line => line.Length > 0)
            .ToList();

    #endregion

    #region Log

    private void LogMessage(string message)
    {
        if (_log.Length > 0)
            _log.AppendLine();
        _log.Append(message);

        LogBox.Text = _log.ToString();
        LogBox.CaretIndex = LogBox.Text.Length; // keep the newest line in view
    }

    private void ClearLog()
    {
        _log.Clear();
        LogBox.Text = "";
    }

    #endregion
}
