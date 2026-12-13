using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;
using OpenUI.Avalonia.Controls;
using OpenUI.Avalonia.Styling;

AppBuilder.Configure<MinimalApp>().UsePlatformDetect().StartWithClassicDesktopLifetime(args);

sealed class MinimalApp : Application
{
    public override void Initialize() => Styles.Add(new FluentTheme());

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var renderer = new OpenUIRenderer { ThemeMode = OpenUIThemeMode.Dark };
            renderer.ActionTriggered += ev => Console.WriteLine($"[Action] {ev.Type}: {ev.HumanFriendlyMessage}");

            renderer.PushChunk("root = Stack([hdr, card, chart])\n");
            renderer.PushChunk("hdr = Header(\"OpenUI.Avalonia Minimal\", \"Native Skia GPU — 25 lines\")\n");
            renderer.PushChunk("card = Card([Metric(\"Conformance\", \"71/71\", \"100%\", \"up\"), Button(\"Ship It\", Action([@ToAssistant(\"Shipped!\")]))])\n");
            renderer.PushChunk("chart = Sparkline([18, 24, 21, 35, 42, 68], \"Native Controls\")\n");
            renderer.EndStream();

            desktop.MainWindow = new Window
            {
                Title = "OpenUI.Avalonia — Minimal",
                Width = 640,
                Height = 520,
                Content = renderer
            };
        }
        base.OnFrameworkInitializationCompleted();
    }
}
