using Avalonia;

namespace OpenUI.Avalonia.Demo;

internal static class Program
{
    public static bool AutoTour { get; private set; }

    [STAThread]
    public static void Main(string[] args)
    {
        AutoTour = args.Any(a => string.Equals(a, "--auto-tour", StringComparison.OrdinalIgnoreCase));
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();
}
