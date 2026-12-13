using Avalonia;
using Avalonia.Controls;
using OpenUI.Avalonia.Library;
using OpenUI.Avalonia.Reconciler;
using OpenUI.Avalonia.Styling;
using OpenUI.Lang.Evaluation;
using OpenUI.Lang.Runtime;
using OpenUI.Lang.Schema;
using OpenUI.Lang.Values;

namespace OpenUI.Avalonia.Controls;

/// <summary>
/// Drop-in Avalonia control that parses, streams, evaluates, and reconciles OpenUI Lang
/// programs into a retained native Skia-backed visual tree.
/// </summary>
public class OpenUIRenderer : UserControl
{
    private readonly ScrollViewer _scroller;
    private readonly Border _rootContainer;
    private readonly VisualReconciler _reconciler;
    private OpenUIThemeMode _themeMode = OpenUIThemeMode.Dark;
    private bool _isStreaming;
    private bool _enableScrolling = true;

    public LibrarySpec Library { get; }
    public OpenUIRuntime Runtime { get; }

    public OpenUIThemeMode ThemeMode
    {
        get => _themeMode;
        set
        {
            if (_themeMode == value) return;
            _themeMode = value;
            RenderCurrentResult(Runtime.CurrentResult);
        }
    }

    public IToolProvider? ToolProvider
    {
        get => Runtime.ToolProvider;
        set => Runtime.ToolProvider = value;
    }

    public bool EnableScrolling
    {
        get => _enableScrolling;
        set
        {
            if (_enableScrolling == value) return;
            _enableScrolling = value;
            Content = _enableScrolling ? _scroller : _rootContainer;
        }
    }

    public bool IsStreaming => _isStreaming;
    public IReadOnlyList<OpenUIError> Errors => Runtime.CurrentResult?.Errors ?? (IReadOnlyList<OpenUIError>)Array.Empty<OpenUIError>();
    public Control? RenderedRoot => _rootContainer.Child;

    public event Action<HostActionEvent>? ActionTriggered;
    public event Action<EvaluationResult>? Rendered;

    public OpenUIRenderer()
        : this(StandardAvaloniaLibrary.CreateSpec(), StandardAvaloniaLibrary.CreateRegistry())
    {
    }

    public OpenUIRenderer(LibrarySpec library, AvaloniaComponentRegistry registry)
    {
        Library = library;
        Runtime = new OpenUIRuntime(library);
        _reconciler = new VisualReconciler(registry);

        _rootContainer = new Border
        {
            Padding = new Thickness(16),
            Background = OpenUITheme.ForMode(_themeMode).SurfaceBackground
        };

        _scroller = new ScrollViewer
        {
            Content = _rootContainer
        };

        Content = _scroller;

        Runtime.StateChanged += OnRuntimeStateChanged;
        Runtime.ActionEmitted += ev => ActionTriggered?.Invoke(ev);
    }

    public EvaluationResult LoadProgram(string programText)
    {
        _isStreaming = false;
        return Runtime.LoadProgram(programText);
    }

    public EvaluationResult PushChunk(string chunk)
    {
        _isStreaming = true;
        return Runtime.PushChunk(chunk);
    }

    public EvaluationResult EndStream()
    {
        _isStreaming = false;
        return Runtime.EndStream();
    }

    public EvaluationResult ApplyPatch(string patchText)
    {
        _isStreaming = false;
        return Runtime.ApplyPatch(patchText);
    }

    public void SetState(string stateName, OpenUIValue value)
        => Runtime.SetState(stateName, value);

    public void Reset()
    {
        _isStreaming = false;
        _reconciler.Clear();
        _rootContainer.Child = null;
        Runtime.Reset();
    }

    private void OnRuntimeStateChanged(EvaluationResult res)
        => RenderCurrentResult(res);

    private void RenderCurrentResult(EvaluationResult? res)
    {
        var theme = OpenUITheme.ForMode(_themeMode);
        _rootContainer.Background = theme.SurfaceBackground;

        if (res == null)
        {
            _rootContainer.Child = null;
            return;
        }

        var control = _reconciler.ReconcileRoot(res.Root, Runtime, theme, _isStreaming);
        if (!ReferenceEquals(_rootContainer.Child, control))
        {
            if (control != null)
            {
                VisualReconciler.DetachFromParent(control, _rootContainer);
            }
            _rootContainer.Child = control;
        }

        Rendered?.Invoke(res);
    }
}
