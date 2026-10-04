using Avalonia;

namespace GcodeCombine;

internal static class Program
{
    // Avalonia isn't ready until AppMain is called: don't use Avalonia or third-party APIs before that.
    [STAThread]
    public static void Main(string[] args) =>
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);

    // Also used by the XAML previewer.
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
