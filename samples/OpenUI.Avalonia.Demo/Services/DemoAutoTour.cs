using Avalonia.Controls;
using Avalonia.Interactivity;
using OpenUI.Avalonia.Controls;

namespace OpenUI.Avalonia.Demo.Services;

internal sealed record AutoTourHooks(
    OpenUIRenderer Renderer,
    ComboBox SpeedCombo,
    TabControl InspectorTabs,
    TextBox LivePromptBox,
    Action<int> SelectScenario,
    Action LoadInstant,
    Action ApplyScenarioPatch,
    Action ToggleTheme,
    Action EnableLiveMode,
    Func<Task> RunLiveGatewayAsync,
    Func<Task> RunFixErrorsAsync,
    Action CloseWindow);

internal static class DemoAutoTour
{
    public static async Task RunAsync(AutoTourHooks h)
    {
        try
        {
            // Beat 1: Streaming Dashboard + Dark/Light toggle
            h.SpeedCombo.SelectedIndex = 0;
            await Task.Delay(7500);
            h.ToggleTheme();
            await Task.Delay(1800);
            h.ToggleTheme();
            await Task.Delay(1200);

            // Beat 2: Interactive Triage
            h.SpeedCombo.SelectedIndex = 1;
            h.SelectScenario(1);
            await Task.Delay(2800);
            var triageInput = FindDescendant<TextBox>(h.Renderer.RenderedRoot);
            if (triageInput != null)
            {
                triageInput.Focus();
                await TypeSlowlyAsync(triageInput, "DB pool exhausted in eu-west-1", 40);
            }
            await Task.Delay(500);
            var toggle = FindDescendant<ToggleSwitch>(h.Renderer.RenderedRoot);
            if (toggle != null) toggle.IsChecked = true;
            await Task.Delay(500);
            var submitBtn = FindDescendant<Button>(h.Renderer.RenderedRoot, b => b.Content?.ToString() == "Submit Triage");
            submitBtn?.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(600);
            h.InspectorTabs.SelectedIndex = 1;
            await Task.Delay(2200);

            // Beat 3: Edit-Mode Patch
            h.InspectorTabs.SelectedIndex = 0;
            h.SelectScenario(2);
            h.LoadInstant();
            await Task.Delay(800);
            var patchInput = FindDescendant<TextBox>(h.Renderer.RenderedRoot);
            if (patchInput != null)
            {
                patchInput.Focus();
                await TypeSlowlyAsync(patchInput, "Preserved across live patch!", 45);
            }
            await Task.Delay(1600);
            h.ApplyScenarioPatch();
            await Task.Delay(3000);

            // Beat 4: Live OpenUI Gateway + Photo Gallery + Fix Errors
            h.InspectorTabs.SelectedIndex = 0;
            h.EnableLiveMode();
            await Task.Delay(900);
            h.LivePromptBox.Text = "Build a concise Punch the viral Japanese monkey showcase with 2 real photos, 3 viral Metrics, and a BarChart";
            var liveTask = h.RunLiveGatewayAsync();
            await Task.WhenAny(liveTask, Task.Delay(90000));
            await Task.Delay(5000);

            if (h.Renderer.Errors.Count > 0)
            {
                h.InspectorTabs.SelectedIndex = 2;
                await Task.Delay(1500);
                var fixTask = h.RunFixErrorsAsync();
                await Task.WhenAny(fixTask, Task.Delay(45000));
                await Task.Delay(2500);
            }

            h.CloseWindow();
        }
        catch
        {
            // Keep auto-tour resilient if window is closed manually mid-run.
        }
    }

    private static async Task TypeSlowlyAsync(TextBox tb, string text, int delayMs)
    {
        tb.Text = string.Empty;
        foreach (var ch in text)
        {
            tb.Text = (tb.Text ?? string.Empty) + ch;
            tb.CaretIndex = tb.Text.Length;
            await Task.Delay(delayMs);
        }
    }

    private static T? FindDescendant<T>(Control? root, Func<T, bool>? predicate = null) where T : Control
    {
        if (root is T match && (predicate == null || predicate(match)))
            return match;

        if (root is Panel p)
        {
            foreach (var child in p.Children)
            {
                var found = FindDescendant(child, predicate);
                if (found != null) return found;
            }
        }
        else if (root is Decorator dec && dec.Child != null)
        {
            return FindDescendant(dec.Child, predicate);
        }
        else if (root is ContentControl cc && cc.Content is Control cChild)
        {
            return FindDescendant(cChild, predicate);
        }
        else if (root is TabControl tc)
        {
            foreach (var item in tc.Items)
            {
                if (item is TabItem ti && ti.Content is Control tiChild)
                {
                    var found = FindDescendant(tiChild, predicate);
                    if (found != null) return found;
                }
            }
        }
        return null;
    }
}
