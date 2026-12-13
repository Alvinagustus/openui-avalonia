using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using OpenUI.Avalonia.Controls;
using OpenUI.Avalonia.Demo.Scenarios;
using OpenUI.Avalonia.Demo.Services;
using OpenUI.Avalonia.Styling;
using OpenUI.Lang.Evaluation;
using OpenUI.Lang.Runtime;

namespace OpenUI.Avalonia.Demo;

public class MainWindow : Window
{
    private readonly OpenUIRenderer _renderer;
    private readonly TextBox _sourceBox;
    private readonly TextBlock _statusText;
    private readonly TextBlock _scenarioDescText;
    private readonly TextBlock _stateDumpText;
    private readonly TextBlock _actionsDumpText;
    private readonly TextBlock _errorsDumpText;
    private readonly TabItem _errorsTab;
    private readonly TabItem _actionsTab;
    private readonly TabControl _inspectorTabs;

    private readonly Button _streamBtn;
    private readonly Button _pauseBtn;
    private readonly Button _stepBtn;
    private readonly Button _instantBtn;
    private readonly Button _applySourceBtn;
    private readonly Button _patchBtn;
    private readonly Button _fixErrorsBtn;
    private readonly Button _themeBtn;
    private readonly ComboBox _speedCombo;

    private readonly Border _topBarBorder;
    private readonly Border _leftPaneBorder;
    private readonly Border _rightCanvasBorder;
    private readonly Border _inspectorBorder;
    private readonly Border _livePanelBorder;
    private readonly TextBox _livePromptBox;
    private readonly Button _liveSendBtn;
    private readonly TextBlock _liveStatusText;

    private readonly List<Button> _scenarioButtons = new();
    private readonly List<Button> _livePresetButtons = new();
    private readonly List<string> _actionLog = new();

    private readonly DispatcherTimer _streamTimer;
    private readonly DispatcherTimer _liveFlushTimer;
    private readonly object _liveChunkLock = new();
    private readonly StringBuilder _livePendingChunks = new();
    private readonly StringBuilder _liveFullSource = new();
    private CancellationTokenSource? _liveCts;
    private DateTime _liveStartedUtc;
    private string? _liveStatusDetail;

    private DemoScenario _activeScenario = DemoScenarios.All[0];
    private bool _liveMode;
    private string _streamTargetSource = string.Empty;
    private int _streamCursor;
    private bool _isPaused;
    private int _charsPerTick = 24;
    private readonly bool _autoTour;

    public MainWindow(bool autoTour = false)
    {
        _autoTour = autoTour;
        Title = "OpenUI.Avalonia — Native Skia Streaming Renderer";
        Width = autoTour ? 1280 : 1360;
        Height = autoTour ? 720 : 840;
        MinWidth = 980;
        MinHeight = 640;
        if (autoTour)
        {
            Position = new PixelPoint(80, 60);
            Topmost = true;
        }

        _renderer = new OpenUIRenderer
        {
            ThemeMode = OpenUIThemeMode.Dark
        };
        _renderer.Rendered += OnRendererUpdated;
        _renderer.ActionTriggered += OnActionTriggered;

        _streamTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(30)
        };
        _streamTimer.Tick += OnStreamTick;

        _liveFlushTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(40)
        };
        _liveFlushTimer.Tick += (_, _) => FlushLiveChunks();

        // Top Bar
        var titleBlock = new TextBlock
        {
            Text = "OpenUI.Avalonia",
            FontSize = 18,
            FontWeight = FontWeight.Bold,
            VerticalAlignment = VerticalAlignment.Center
        };

        var specBadge = new Border
        {
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(10, 4),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = "59/59 OpenUI 1.0 Spec • 34 Controls • Skia GPU",
                FontSize = 11,
                FontWeight = FontWeight.SemiBold
            }
        };

        var scenarioBar = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center
        };

        for (var i = 0; i < DemoScenarios.All.Count; i++)
        {
            var idx = i;
            var sc = DemoScenarios.All[i];
            var btn = new Button
            {
                Content = sc.Title,
                Padding = new Thickness(10, 6),
                FontSize = 12
            };
            btn.Click += (_, _) => SelectScenario(idx);
            _scenarioButtons.Add(btn);
            scenarioBar.Children.Add(btn);
        }

        var liveBtn = new Button
        {
            Content = "5. Live LLM",
            Padding = new Thickness(10, 6),
            FontSize = 12
        };
        liveBtn.Click += (_, _) => EnableLiveMode();
        _scenarioButtons.Add(liveBtn);
        scenarioBar.Children.Add(liveBtn);

        _themeBtn = new Button
        {
            Content = "Light Mode",
            Padding = new Thickness(10, 6),
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center
        };
        _themeBtn.Click += (_, _) => ToggleTheme();

        var topGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*,Auto")
        };
        var brandStack = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            Margin = new Thickness(0, 0, 12, 0),
            Children = { titleBlock, specBadge }
        };
        Grid.SetColumn(brandStack, 0);
        Grid.SetColumn(scenarioBar, 2);
        Grid.SetColumn(_themeBtn, 3);
        topGrid.Children.Add(brandStack);
        topGrid.Children.Add(scenarioBar);
        topGrid.Children.Add(_themeBtn);

        _topBarBorder = new Border
        {
            Padding = new Thickness(14, 10),
            BorderThickness = new Thickness(0, 0, 0, 1),
            Child = topGrid
        };

        // Left Pane: Controls + Live Panel + Source Editor
        _streamBtn = new Button { Content = "Stream", Padding = new Thickness(10, 5), FontSize = 12 };
        _streamBtn.Click += (_, _) => StartStreamingFromBeginning();

        _pauseBtn = new Button { Content = "Pause", Padding = new Thickness(10, 5), FontSize = 12, IsEnabled = false };
        _pauseBtn.Click += (_, _) => TogglePause();

        _stepBtn = new Button { Content = "Step", Padding = new Thickness(10, 5), FontSize = 12 };
        _stepBtn.Click += (_, _) => StepStream();

        _instantBtn = new Button { Content = "Instant", Padding = new Thickness(10, 5), FontSize = 12 };
        _instantBtn.Click += (_, _) => LoadInstant();

        _speedCombo = new ComboBox
        {
            FontSize = 12,
            Width = 96,
            ItemsSource = new[] { "Slow", "Normal", "Fast" },
            SelectedIndex = 1
        };
        _speedCombo.SelectionChanged += (_, _) => UpdateSpeed();

        _applySourceBtn = new Button { Content = "Apply Source", Padding = new Thickness(10, 5), FontSize = 12 };
        _applySourceBtn.Click += (_, _) => ApplyEditedSource();

        _patchBtn = new Button
        {
            Content = "Apply Edit Patch",
            Padding = new Thickness(10, 5),
            FontSize = 12,
            IsEnabled = false
        };
        _patchBtn.Click += (_, _) => ApplyScenarioPatch();

        _fixErrorsBtn = new Button
        {
            Content = "Fix Errors",
            Padding = new Thickness(10, 5),
            FontSize = 12,
            IsEnabled = false
        };
        _fixErrorsBtn.Click += async (_, _) => await RunFixErrorsAsync();

        var transportWrap = new WrapPanel
        {
            Orientation = Orientation.Horizontal
        };
        foreach (var ctrl in new Control[] { _streamBtn, _pauseBtn, _stepBtn, _instantBtn, _speedCombo, _applySourceBtn, _patchBtn, _fixErrorsBtn })
        {
            ctrl.Margin = new Thickness(0, 0, 6, 6);
            transportWrap.Children.Add(ctrl);
        }

        _scenarioDescText = new TextBlock
        {
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap
        };

        // Live LLM Panel
        GatewayClient.IsConfigured(out var providerLabel);
        _liveStatusText = new TextBlock
        {
            Text = providerLabel,
            FontSize = 11,
            TextWrapping = TextWrapping.Wrap
        };
        _livePromptBox = new TextBox
        {
            Watermark = "e.g. Build a SaaS revenue dashboard with a bar chart, KPIs, and customer table",
            Text = "Build a cloud cluster dashboard with 3 KPI metrics, a bar chart, and a service health table",
            FontSize = 12,
            Margin = new Thickness(0, 0, 8, 0)
        };
        _liveSendBtn = new Button
        {
            Content = "Generate & Stream",
            Padding = new Thickness(12, 6),
            FontSize = 12
        };
        _liveSendBtn.Click += async (_, _) => await RunLiveGatewayAsync();

        var liveInputRow = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto")
        };
        Grid.SetColumn(_livePromptBox, 0);
        Grid.SetColumn(_liveSendBtn, 1);
        liveInputRow.Children.Add(_livePromptBox);
        liveInputRow.Children.Add(_liveSendBtn);

        var livePresets = new (string Label, string Prompt)[]
        {
            ("Cluster Dashboard", "Build a cloud cluster dashboard with 3 KPI metrics, a bar chart, and a service health table"),
            ("Incident Triage", "Build an incident triage form with title Input, severity Select, escalation Toggle, and Submit Button"),
            ("SaaS Analytics", "Build a quarterly SaaS analytics view with a LineChart, a PieChart breakdown, and summary Metrics"),
            ("Diagnostics Tabs", "Build a tabbed system diagnostics panel with Tabs for Overview, Alerts Callouts, and Resource ProgressBars"),
            ("Photo Gallery", "Build a showcase page for Punch the viral Japanese monkey with real photos, story tabs, and viral stats")
        };

        var presetWrap = new WrapPanel
        {
            Orientation = Orientation.Horizontal
        };

        foreach (var preset in livePresets)
        {
            var promptText = preset.Prompt;
            var chip = new Button
            {
                Content = preset.Label,
                Padding = new Thickness(8, 3),
                FontSize = 11,
                CornerRadius = new CornerRadius(12),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 6, 4)
            };
            chip.Click += async (_, _) =>
            {
                _livePromptBox.Text = promptText;
                if (GatewayClient.IsConfigured(out _) && _liveSendBtn.IsEnabled)
                {
                    await RunLiveGatewayAsync();
                }
            };
            _livePresetButtons.Add(chip);
            presetWrap.Children.Add(chip);
        }

        _livePanelBorder = new Border
        {
            IsVisible = false,
            CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(10),
            Child = new StackPanel
            {
                Spacing = 6,
                Children = { _liveStatusText, liveInputRow, presetWrap }
            }
        };

        _sourceBox = new TextBox
        {
            AcceptsReturn = true,
            TextWrapping = TextWrapping.NoWrap,
            FontFamily = new FontFamily("Cascadia Code, Consolas, Courier New, monospace"),
            FontSize = 12.5,
            [ScrollViewer.HorizontalScrollBarVisibilityProperty] = ScrollBarVisibility.Auto,
            [ScrollViewer.VerticalScrollBarVisibilityProperty] = ScrollBarVisibility.Auto
        };

        _scenarioDescText.Margin = new Thickness(0, 2, 0, 8);
        _livePanelBorder.Margin = new Thickness(0, 0, 0, 8);

        var leftGrid = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,Auto,Auto,*")
        };
        Grid.SetRow(transportWrap, 0);
        Grid.SetRow(_scenarioDescText, 1);
        Grid.SetRow(_livePanelBorder, 2);
        Grid.SetRow(_sourceBox, 3);
        leftGrid.Children.Add(transportWrap);
        leftGrid.Children.Add(_scenarioDescText);
        leftGrid.Children.Add(_livePanelBorder);
        leftGrid.Children.Add(_sourceBox);

        _leftPaneBorder = new Border
        {
            Padding = new Thickness(12),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Child = leftGrid
        };

        // Right Pane: Live Skia Canvas + Inspector
        _statusText = new TextBlock
        {
            Text = "Ready",
            FontSize = 12,
            FontWeight = FontWeight.Medium,
            Margin = new Thickness(0, 0, 0, 6)
        };

        var canvasGrid = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,*")
        };
        Grid.SetRow(_statusText, 0);
        Grid.SetRow(_renderer, 1);
        canvasGrid.Children.Add(_statusText);
        canvasGrid.Children.Add(_renderer);

        _rightCanvasBorder = new Border
        {
            Padding = new Thickness(12),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Child = canvasGrid
        };

        // Inspector Tabs
        _stateDumpText = MakeInspectorTextBlock("(no $state variables)");
        _actionsDumpText = MakeInspectorTextBlock("(no actions triggered yet)");
        _errorsDumpText = MakeInspectorTextBlock("0 errors");

        _actionsTab = new TabItem
        {
            Header = "Actions (0)",
            Content = new ScrollViewer { Content = _actionsDumpText }
        };
        _errorsTab = new TabItem
        {
            Header = "Errors (0)",
            Content = new ScrollViewer { Content = _errorsDumpText }
        };

        _inspectorTabs = new TabControl
        {
            Items =
            {
                new TabItem
                {
                    Header = "$state",
                    Content = new ScrollViewer { Content = _stateDumpText }
                },
                _actionsTab,
                _errorsTab
            }
        };

        _inspectorBorder = new Border
        {
            Padding = new Thickness(8),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Child = _inspectorTabs
        };

        var rightGrid = new Grid
        {
            RowDefinitions = new RowDefinitions("72*,6,28*")
        };
        var rightSplitter = new GridSplitter
        {
            Height = 6,
            ResizeDirection = GridResizeDirection.Rows,
            Background = Brushes.Transparent
        };
        Grid.SetRow(_rightCanvasBorder, 0);
        Grid.SetRow(rightSplitter, 1);
        Grid.SetRow(_inspectorBorder, 2);
        rightGrid.Children.Add(_rightCanvasBorder);
        rightGrid.Children.Add(rightSplitter);
        rightGrid.Children.Add(_inspectorBorder);

        var mainSplit = new Grid
        {
            Margin = new Thickness(12),
            ColumnDefinitions = new ColumnDefinitions("42*,6,58*")
        };
        var colSplitter = new GridSplitter
        {
            Width = 6,
            ResizeDirection = GridResizeDirection.Columns,
            Background = Brushes.Transparent
        };
        Grid.SetColumn(_leftPaneBorder, 0);
        Grid.SetColumn(colSplitter, 1);
        Grid.SetColumn(rightGrid, 2);
        mainSplit.Children.Add(_leftPaneBorder);
        mainSplit.Children.Add(colSplitter);
        mainSplit.Children.Add(rightGrid);

        var rootShell = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,*")
        };
        Grid.SetRow(_topBarBorder, 0);
        Grid.SetRow(mainSplit, 1);
        rootShell.Children.Add(_topBarBorder);
        rootShell.Children.Add(mainSplit);

        Content = rootShell;

        ApplyChromeTheme(OpenUITheme.Dark, specBadge);

        Opened += (_, _) =>
        {
            SelectScenario(0);
            if (_autoTour)
            {
                _ = RunAutoTourAsync();
            }
        };
    }

    private static TextBlock MakeInspectorTextBlock(string initial) => new()
    {
        Text = initial,
        FontFamily = new FontFamily("Cascadia Code, Consolas, Courier New, monospace"),
        FontSize = 12,
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(6)
    };

    private void SelectScenario(int index)
    {
        CancelLiveStream();
        _liveMode = false;
        _livePanelBorder.IsVisible = false;
        _activeScenario = DemoScenarios.All[index];

        _scenarioDescText.Text = _activeScenario.Description;
        _patchBtn.IsEnabled = _activeScenario.PatchSource != null;
        _streamTargetSource = _activeScenario.Source.Replace("\r\n", "\n");

        HighlightScenarioButton(index);
        StartStreamingFromBeginning();
    }

    private void EnableLiveMode()
    {
        _streamTimer.Stop();
        _liveMode = true;
        _livePanelBorder.IsVisible = true;
        _patchBtn.IsEnabled = false;
        _scenarioDescText.Text = "Live SSE streaming from Thesys OpenUI Gateway or OpenAI-compatible endpoint.";
        HighlightScenarioButton(_scenarioButtons.Count - 1);

        GatewayClient.IsConfigured(out var label);
        _liveStatusText.Text = label;
    }

    private void HighlightScenarioButton(int activeIdx)
    {
        var theme = OpenUITheme.ForMode(_renderer.ThemeMode);
        for (var i = 0; i < _scenarioButtons.Count; i++)
        {
            var btn = _scenarioButtons[i];
            if (i == activeIdx)
            {
                btn.Background = theme.Accent;
                btn.Foreground = theme.AccentForeground;
            }
            else
            {
                btn.ClearValue(BackgroundProperty);
                btn.ClearValue(ForegroundProperty);
            }
        }
    }

    private void StartStreamingFromBeginning()
    {
        _streamTimer.Stop();
        _isPaused = false;
        _pauseBtn.Content = "Pause";
        _pauseBtn.IsEnabled = true;

        if (_liveMode)
        {
            _streamTargetSource = _sourceBox.Text ?? string.Empty;
        }

        _streamCursor = 0;
        _actionLog.Clear();
        _actionsDumpText.Text = "(no actions triggered yet)";
        _actionsTab.Header = "Actions (0)";

        _renderer.Reset();
        _sourceBox.Text = string.Empty;
        _statusText.Text = "Streaming 0 / " + _streamTargetSource.Length + " chars...";
        _streamTimer.Start();
    }

    private void TogglePause()
    {
        if (_streamCursor >= _streamTargetSource.Length) return;

        _isPaused = !_isPaused;
        if (_isPaused)
        {
            _streamTimer.Stop();
            _pauseBtn.Content = "Resume";
            _statusText.Text = $"Paused at {_streamCursor} / {_streamTargetSource.Length} chars";
        }
        else
        {
            _pauseBtn.Content = "Pause";
            _streamTimer.Start();
        }
    }

    private void StepStream()
    {
        _streamTimer.Stop();
        _isPaused = true;
        _pauseBtn.Content = "Resume";

        if (_streamCursor == 0 && _renderer.RenderedRoot == null)
        {
            _renderer.Reset();
            _sourceBox.Text = string.Empty;
        }

        AdvanceStream(40);
    }

    private void LoadInstant()
    {
        _streamTimer.Stop();
        _isPaused = false;
        _pauseBtn.Content = "Pause";
        _pauseBtn.IsEnabled = false;

        var src = _liveMode ? (_sourceBox.Text ?? string.Empty) : _streamTargetSource;
        _streamCursor = src.Length;
        _sourceBox.Text = src;
        _renderer.Reset();
        _renderer.LoadProgram(src);
        _statusText.Text = $"Rendered (instant) • {_renderer.Errors.Count} error(s)";
    }

    private void ApplyEditedSource()
    {
        _streamTimer.Stop();
        _isPaused = false;
        _pauseBtn.Content = "Pause";
        _pauseBtn.IsEnabled = false;

        var text = _sourceBox.Text ?? string.Empty;
        _streamTargetSource = text;
        _streamCursor = text.Length;
        _renderer.Reset();
        _renderer.LoadProgram(text);
        _statusText.Text = $"Applied edited source • {_renderer.Errors.Count} error(s)";
    }

    private void ApplyScenarioPatch()
    {
        if (_activeScenario.PatchSource == null) return;
        _streamTimer.Stop();
        _isPaused = false;
        _pauseBtn.Content = "Pause";
        _pauseBtn.IsEnabled = false;

        // If still mid-stream, finish loading base first before patching
        if (_streamCursor < _streamTargetSource.Length)
        {
            _renderer.Reset();
            _renderer.LoadProgram(_streamTargetSource);
        }

        var patch = _activeScenario.PatchSource.Replace("\r\n", "\n");
        _renderer.ApplyPatch(patch);
        _sourceBox.Text = _renderer.Runtime.CurrentSource;
        _streamCursor = _sourceBox.Text.Length;
        _statusText.Text = $"Edit-mode patch applied (TextBox focus/text preserved) • {_renderer.Errors.Count} error(s)";
    }

    private void UpdateSpeed()
    {
        switch (_speedCombo.SelectedIndex)
        {
            case 0:
                _charsPerTick = 10;
                _streamTimer.Interval = TimeSpan.FromMilliseconds(45);
                break;
            case 2:
                _charsPerTick = 60;
                _streamTimer.Interval = TimeSpan.FromMilliseconds(20);
                break;
            default:
                _charsPerTick = 24;
                _streamTimer.Interval = TimeSpan.FromMilliseconds(30);
                break;
        }
    }

    private void OnStreamTick(object? sender, EventArgs e)
    {
        AdvanceStream(_charsPerTick);
    }

    private void AdvanceStream(int count)
    {
        if (_streamCursor >= _streamTargetSource.Length)
        {
            _streamTimer.Stop();
            _pauseBtn.IsEnabled = false;
            _renderer.EndStream();
            _statusText.Text = $"Stream complete ({_streamTargetSource.Length} chars) • {_renderer.Errors.Count} error(s)";
            return;
        }

        var len = Math.Min(count, _streamTargetSource.Length - _streamCursor);
        var chunk = _streamTargetSource.Substring(_streamCursor, len);
        _streamCursor += len;

        _sourceBox.Text = _streamTargetSource.Substring(0, _streamCursor);
        _sourceBox.CaretIndex = _sourceBox.Text.Length;

        _renderer.PushChunk(chunk);

        if (_streamCursor >= _streamTargetSource.Length)
        {
            _streamTimer.Stop();
            _pauseBtn.IsEnabled = false;
            _renderer.EndStream();
            _statusText.Text = $"Stream complete ({_streamTargetSource.Length} chars) • {_renderer.Errors.Count} error(s)";
        }
        else
        {
            _statusText.Text = $"Streaming {_streamCursor} / {_streamTargetSource.Length} chars...";
        }
    }

    private void FlushLiveChunks()
    {
        string batch;
        lock (_liveChunkLock)
        {
            if (_livePendingChunks.Length == 0)
            {
                if (_liveFullSource.Length == 0 && _liveCts != null)
                {
                    var label = _liveStatusDetail ?? "Waiting for first token";
                    _statusText.Text = $"{label} ({(DateTime.UtcNow - _liveStartedUtc).TotalSeconds:0.0}s)...";
                }
                return;
            }
            batch = _livePendingChunks.ToString();
            _livePendingChunks.Clear();
        }

        try
        {
            _liveFullSource.Append(batch);
            _sourceBox.Text = _liveFullSource.ToString();
            _sourceBox.CaretIndex = _sourceBox.Text.Length;
            _renderer.PushChunk(batch);
            _statusText.Text = $"Live LLM streaming ({_liveFullSource.Length} chars)...";
        }
        catch (Exception ex)
        {
            _statusText.Text = "Render error: " + ex.Message;
        }
    }

    private async Task RunLiveGatewayAsync()
    {
        var prompt = _livePromptBox.Text?.Trim();
        if (string.IsNullOrWhiteSpace(prompt)) return;

        await RunGatewayStreamAsync(
            (onChunk, ct, onStatus) => GatewayClient.StreamAsync(prompt, onChunk, ct, onStatus),
            "Connecting to OpenUI Gateway...");
    }

    private async Task RunFixErrorsAsync()
    {
        if (_renderer.Errors.Count == 0) return;

        if (!GatewayClient.IsConfigured(out _))
        {
            _statusText.Text = "Add THESYS_API_KEY in .env.local to auto-fix errors via OpenUI Gateway.";
            return;
        }

        var source = _sourceBox.Text ?? string.Empty;
        var errors = _renderer.Errors
            .Select(e => $"[{e.Code}] ({e.StatementId ?? "?"}) {e.Message}")
            .ToList();

        await RunGatewayStreamAsync(
            (onChunk, ct, onStatus) => GatewayClient.FixErrorsAsync(source, errors, onChunk, ct, onStatus),
            $"Fixing {errors.Count} error(s) with OpenUI Gateway...");
    }

    private async Task RunGatewayStreamAsync(
        Func<Action<string>, CancellationToken, Action<string>, Task> streamAction,
        string initialStatus)
    {
        CancelLiveStream();
        _liveCts = new CancellationTokenSource();
        var ct = _liveCts.Token;

        lock (_liveChunkLock)
        {
            _livePendingChunks.Clear();
            _liveStatusDetail = null;
        }
        _liveFullSource.Clear();
        _liveStartedUtc = DateTime.UtcNow;

        _liveSendBtn.IsEnabled = false;
        _fixErrorsBtn.IsEnabled = false;
        foreach (var chip in _livePresetButtons) chip.IsEnabled = false;
        _renderer.Reset();
        _sourceBox.Text = string.Empty;
        _statusText.Text = initialStatus;
        _liveFlushTimer.Start();

        try
        {
            await Task.Run(() => streamAction(chunk =>
            {
                lock (_liveChunkLock)
                {
                    _livePendingChunks.Append(chunk);
                }
            }, ct, status =>
            {
                lock (_liveChunkLock)
                {
                    _liveStatusDetail = status;
                }
            }), ct);

            _liveFlushTimer.Stop();
            FlushLiveChunks();

            _renderer.EndStream();
            _streamTargetSource = _liveFullSource.ToString();
            _streamCursor = _streamTargetSource.Length;
            _statusText.Text = $"Live stream complete ({_liveFullSource.Length} chars) • {_renderer.Errors.Count} error(s)";
        }
        catch (OperationCanceledException)
        {
            _statusText.Text = "Live stream cancelled.";
        }
        catch (Exception ex)
        {
            _statusText.Text = "Gateway error: " + ex.Message;
        }
        finally
        {
            _liveFlushTimer.Stop();
            _liveSendBtn.IsEnabled = true;
            foreach (var chip in _livePresetButtons) chip.IsEnabled = true;
            _fixErrorsBtn.IsEnabled = _renderer.Errors.Count > 0;
        }
    }

    private void CancelLiveStream()
    {
        _liveFlushTimer.Stop();
        if (_liveCts != null)
        {
            _liveCts.Cancel();
            _liveCts.Dispose();
            _liveCts = null;
        }
    }

    private void OnRendererUpdated(EvaluationResult res)
    {
        // Update $state dump
        var state = _renderer.Runtime.StateStore;
        if (state.Count == 0)
        {
            _stateDumpText.Text = "(no $state variables)";
        }
        else
        {
            var sb = new StringBuilder();
            foreach (var kv in state)
            {
                sb.AppendLine($"{kv.Key} = {kv.Value.ToJsonNode()?.ToJsonString() ?? "null"}");
            }
            _stateDumpText.Text = sb.ToString().TrimEnd();
        }

        // Update Errors dump
        _errorsTab.Header = $"Errors ({res.Errors.Count})";
        _fixErrorsBtn.Content = res.Errors.Count > 0 ? $"Fix Errors ({res.Errors.Count})" : "Fix Errors";
        _fixErrorsBtn.IsEnabled = res.Errors.Count > 0 && _liveSendBtn.IsEnabled;
        if (res.Errors.Count == 0)
        {
            _errorsDumpText.Text = "0 errors";
        }
        else
        {
            var sb = new StringBuilder();
            foreach (var err in res.Errors)
            {
                sb.AppendLine($"[{err.Code}] ({err.StatementId ?? "?"}) {err.Message}");
            }
            _errorsDumpText.Text = sb.ToString().TrimEnd();
        }
    }

    private void OnActionTriggered(HostActionEvent ev)
    {
        var line = $"[{DateTime.Now:HH:mm:ss}] {ev.Type}: \"{ev.HumanFriendlyMessage}\" | form={ev.FormName ?? "-"} | state={ev.FormState.ToJsonString()}";
        _actionLog.Insert(0, line);
        _actionsTab.Header = $"Actions ({_actionLog.Count})";
        _actionsDumpText.Text = string.Join(Environment.NewLine, _actionLog);
    }

    private void ToggleTheme()
    {
        var next = _renderer.ThemeMode == OpenUIThemeMode.Dark
            ? OpenUIThemeMode.Light
            : OpenUIThemeMode.Dark;

        _renderer.ThemeMode = next;
        _themeBtn.Content = next == OpenUIThemeMode.Dark ? "Light Mode" : "Dark Mode";

        if (Application.Current != null)
        {
            Application.Current.RequestedThemeVariant = next == OpenUIThemeMode.Dark
                ? ThemeVariant.Dark
                : ThemeVariant.Light;
        }

        ApplyChromeTheme(OpenUITheme.ForMode(next), null);

        var activeIdx = _liveMode ? _scenarioButtons.Count - 1 : DemoScenarios.All.ToList().IndexOf(_activeScenario);
        if (activeIdx >= 0) HighlightScenarioButton(activeIdx);
    }

    private void ApplyChromeTheme(OpenUITheme theme, Border? specBadge)
    {
        Background = theme.SurfaceBackground;
        _topBarBorder.Background = theme.CardBackground;
        _topBarBorder.BorderBrush = theme.BorderBrush;

        _leftPaneBorder.Background = theme.CardBackground;
        _leftPaneBorder.BorderBrush = theme.BorderBrush;

        _rightCanvasBorder.Background = theme.CardBackground;
        _rightCanvasBorder.BorderBrush = theme.BorderBrush;

        _inspectorBorder.Background = theme.CardBackground;
        _inspectorBorder.BorderBrush = theme.BorderBrush;

        _livePanelBorder.Background = theme.SunkBackground;
        _livePanelBorder.BorderBrush = theme.BorderBrush;

        _scenarioDescText.Foreground = theme.TextSecondary;
        _statusText.Foreground = theme.TextSecondary;
        _liveStatusText.Foreground = theme.TextMuted;

        foreach (var chip in _livePresetButtons)
        {
            chip.Background = theme.CardBackground;
            chip.BorderBrush = theme.BorderBrush;
            chip.Foreground = theme.TextSecondary;
        }

        _fixErrorsBtn.Background = theme.WarningBg;
        _fixErrorsBtn.BorderBrush = theme.WarningBorder;
        _fixErrorsBtn.Foreground = theme.WarningText;
        _fixErrorsBtn.BorderThickness = new Thickness(1);

        if (specBadge != null)
        {
            specBadge.Background = theme.InfoBg;
            specBadge.BorderBrush = theme.InfoBorder;
            specBadge.BorderThickness = new Thickness(1);
            if (specBadge.Child is TextBlock tb)
            {
                tb.Foreground = theme.InfoText;
            }
        }
    }

    private async Task RunAutoTourAsync()
    {
        try
        {
            // Beat 1: Scenario 1 — Streaming Dashboard (0.0s - 10.5s)
            _speedCombo.SelectedIndex = 0; // Slow so Skia charts visibly stream
            await Task.Delay(7500);
            ToggleTheme(); // Light Mode
            await Task.Delay(1800);
            ToggleTheme(); // Dark Mode
            await Task.Delay(1200);

            // Beat 2: Scenario 2 — Interactive Triage (10.5s - 20.5s)
            _speedCombo.SelectedIndex = 1; // Normal
            SelectScenario(1);
            await Task.Delay(2800);
            var triageInput = FindDescendant<TextBox>(_renderer.RenderedRoot);
            if (triageInput != null)
            {
                triageInput.Focus();
                await TypeSlowlyAsync(triageInput, "DB pool exhausted in eu-west-1", 40);
            }
            await Task.Delay(500);
            var toggle = FindDescendant<ToggleSwitch>(_renderer.RenderedRoot);
            if (toggle != null) toggle.IsChecked = true;
            await Task.Delay(500);
            var submitBtn = FindDescendant<Button>(_renderer.RenderedRoot, b => b.Content?.ToString() == "Submit Triage");
            submitBtn?.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(600);
            _inspectorTabs.SelectedIndex = 1; // Actions tab
            await Task.Delay(2200);

            // Beat 3: Scenario 3 — Edit-Mode Patch (20.5s - 31.5s)
            _inspectorTabs.SelectedIndex = 0; // $state tab
            SelectScenario(2);
            LoadInstant();
            await Task.Delay(800);
            var patchInput = FindDescendant<TextBox>(_renderer.RenderedRoot);
            if (patchInput != null)
            {
                patchInput.Focus();
                await TypeSlowlyAsync(patchInput, "Preserved across live patch!", 45);
            }
            await Task.Delay(1600);
            ApplyScenarioPatch();
            await Task.Delay(3000);

            // Beat 4: Scenario 5 — Live OpenUI Gateway + Photo Gallery + Fix Errors
            _inspectorTabs.SelectedIndex = 0;
            EnableLiveMode();
            await Task.Delay(900);
            var photoChip = _livePresetButtons.FirstOrDefault(b => b.Content?.ToString() == "Photo Gallery");
            if (photoChip != null)
            {
                _livePromptBox.Text = "Build a showcase page for Punch the viral Japanese monkey with real photos, story tabs, and viral stats";
            }
            var liveTask = RunLiveGatewayAsync();
            await Task.WhenAny(liveTask, Task.Delay(45000));
            await Task.Delay(4500); // Allow async Image downloads to render real photos

            if (_renderer.Errors.Count > 0)
            {
                _inspectorTabs.SelectedIndex = 2; // Errors tab
                await Task.Delay(1500);
                var fixTask = RunFixErrorsAsync();
                await Task.WhenAny(fixTask, Task.Delay(16000));
                await Task.Delay(2500);
            }

            Close();
        }
        catch
        {
            // Never crash auto-tour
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
