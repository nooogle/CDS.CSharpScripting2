using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Styling;
using Avalonia.Threading;
using AvaloniaEdit;
using CDS.CSharpScript2.Classification;
using CDS.CSharpScript2.Editors;
using Microsoft.CodeAnalysis;
using System.Collections.Immutable;

namespace CDS.CSharpScript2.AvaloniaEditor;

/// <summary>
/// Cross-platform C# script editor control built on AvaloniaEdit, with Roslyn-driven syntax
/// colouring and live error/warning squiggles.
/// </summary>
/// <remarks>
/// Set <see cref="Environment"/> to start live analysis. Analysis runs in two cadences, matching
/// the Scintilla editor: a fast syntax-only pass colours newly typed code, and a slower debounced
/// full pass produces diagnostics and semantically refined colouring once typing pauses.
/// <see cref="Script"/> (two-way) and <see cref="Environment"/> can be set directly or bound.
/// Dispose the control when it is no longer needed to release the underlying Roslyn workspace.
/// </remarks>
public partial class AvaloniaScriptEditor : UserControl, IScriptEditor
{
    /// <summary>
    /// Identifies the <see cref="Script"/> property. Binds two-way by default, so a bound view
    /// model follows the user's typing.
    /// </summary>
    public static readonly DirectProperty<AvaloniaScriptEditor, string> ScriptProperty =
        AvaloniaProperty.RegisterDirect<AvaloniaScriptEditor, string>(
            nameof(Script),
            editor => editor.Script,
            (editor, value) => editor.SetFromProperty(() => editor.Script = value),
            unsetValue: string.Empty,
            defaultBindingMode: BindingMode.TwoWay);

    /// <summary>
    /// Identifies the <see cref="Environment"/> property.
    /// </summary>
    public static readonly DirectProperty<AvaloniaScriptEditor, ScriptEnvironment?> EnvironmentProperty =
        AvaloniaProperty.RegisterDirect<AvaloniaScriptEditor, ScriptEnvironment?>(
            nameof(Environment),
            editor => editor.Environment,
            (editor, value) => editor.SetFromProperty(() => editor.Environment = value));

    /// <summary>
    /// Identifies the <see cref="WordWrap"/> property.
    /// </summary>
    public static readonly StyledProperty<bool> WordWrapProperty =
        AvaloniaProperty.Register<AvaloniaScriptEditor, bool>(nameof(WordWrap), defaultValue: true);

    private const string ToolTipBorderThicknessKey = "ToolTipBorderThemeThickness";

    private static readonly Uri s_editThemeUri = new("avares://AvaloniaEdit/Themes/Fluent/AvaloniaEdit.xaml");

    private static readonly TimeSpan SyntacticPassDelay = TimeSpan.FromMilliseconds(60);
    private static readonly TimeSpan FullPassDelay = TimeSpan.FromMilliseconds(500);

    private readonly TextEditor _textEditor;
    private readonly ClassificationColorizer _colorizer = new();
    private readonly DiagnosticRenderer _diagnosticRenderer;
    private readonly DispatcherTimer _syntacticTimer;
    private readonly DispatcherTimer _fullPassTimer;

    private ScriptEnvironment? _environment;
    private EditorManager? _manager;
    private EditorTheme? _theme;

    // The text ScriptProperty last reported, needed as the old value of its next change.
    private string _reportedScript = string.Empty;
    private bool _reportingScript;
    private ImmutableArray<Diagnostic> _currentDiagnostics = [];
    private ExecutableScript? _currentCompiledScript;

    // Version counters: an async pass applies its result only if the document (and the editor's
    // environment) still stand where they were when the pass began.
    private int _documentVersion;
    private int _colouredDocumentVersion = -1;
    private int _analysedDocumentVersion = -1;
    private int _editorStateVersion;

    // The document version most recently handed to the manager, so CompileAsync only refreshes
    // the manager's document (which discards its compile cache) when the text has moved on.
    private int _managerDocumentVersion = -1;

    private CancellationTokenSource? _syntacticCts;
    private CancellationTokenSource? _analysisCts;
    private bool _syntacticPassInProgress;
    private bool _analysisInProgress;
    private bool _disposed;

    /// <inheritdoc/>
    public event EventHandler<DiagnosticsUpdatedEventArgs>? DiagnosticsUpdated;

    /// <inheritdoc/>
    public event EventHandler? ScriptChanged;

    /// <summary>
    /// Initialises a new instance of the <see cref="AvaloniaScriptEditor"/> class.
    /// </summary>
    public AvaloniaScriptEditor()
    {
        EnsureEditTheme();

        _textEditor = new TextEditor
        {
            ShowLineNumbers = true,
            FontFamily = new FontFamily("Cascadia Code, Cascadia Mono, Menlo, Consolas, monospace"),
            FontSize = 14,
            [!TextEditor.WordWrapProperty] = this[!WordWrapProperty],
        };

        _textEditor.Options.ConvertTabsToSpaces = true;
        _textEditor.Options.IndentationSize = 4;
        _textEditor.Options.HighlightCurrentLine = true;

        _diagnosticRenderer = new DiagnosticRenderer(_textEditor.Document);

        var textView = _textEditor.TextArea.TextView;
        textView.LineTransformers.Add(_colorizer);
        textView.BackgroundRenderers.Add(_diagnosticRenderer);

        _textEditor.TextChanged += OnTextChanged;

        _syntacticTimer = new DispatcherTimer { Interval = SyntacticPassDelay };
        _syntacticTimer.Tick += OnSyntacticTimerTick;

        _fullPassTimer = new DispatcherTimer { Interval = FullPassDelay };
        _fullPassTimer.Tick += OnFullPassTimerTick;

        InitialiseCompletion();
        InitialiseCallTips();
        InitialiseHover();
        InitialiseHelp();

        ActualThemeVariantChanged += (_, _) => ApplyTheme();

        Content = _textEditor;
        ApplyTheme();
    }

    /// <summary>
    /// Gives the app AvaloniaEdit's theme if it has none. Without it TextEditor has no appearance:
    /// it shows as a blank area, with no error.
    /// </summary>
    /// <remarks>
    /// It has to be app-wide. The completion and call tip popups belong to the window rather than
    /// to this control, so a theme on the control does not reach them.
    /// </remarks>
    private static void EnsureEditTheme()
    {
        if (Application.Current is not { } app)
        {
            return;
        }

        // Inserting first means lowest priority, so the app's own styles still win.
        if (!app.TryGetResource(typeof(TextEditor), app.ActualThemeVariant, out _))
        {
            app.Styles.Insert(0, new StyleInclude(s_editThemeUri) { Source = s_editThemeUri });
        }

        // AvaloniaEdit's completion list needs this, and Fluent2Theme does not define it. The list
        // would fail to open, again with no visible error.
        if (!app.TryGetResource(ToolTipBorderThicknessKey, app.ActualThemeVariant, out _))
        {
            app.Styles.Insert(0, new Styles
            {
                Resources = new ResourceDictionary { [ToolTipBorderThicknessKey] = new Thickness(1) },
            });
        }
    }

    // ── IScriptEditor ────────────────────────────────────────────────────────

    /// <inheritdoc/>
    public ScriptEnvironment? Environment
    {
        get => _environment;
        set
        {
            ThrowIfDisposed();

            var previous = _environment;

            _editorStateVersion++;
            CancelPendingPasses();
            _manager?.Dispose();
            _environment = value;
            _manager = value is null ? null : new EditorManager(value);
            _currentCompiledScript = null;
            _managerDocumentVersion = -1;

            // Force both passes to rerun against the new environment.
            _colouredDocumentVersion = -1;
            _analysedDocumentVersion = -1;

            if (_manager is not null)
            {
                Restart(_syntacticTimer);
                Restart(_fullPassTimer);
            }
            else
            {
                ClearAnalysis();
            }

            RaisePropertyChanged(EnvironmentProperty, previous, value);
        }
    }

    /// <inheritdoc/>
    public string Script
    {
        get => _textEditor.Text;
        set
        {
            ThrowIfDisposed();

            // Setting the text resets the caret and the undo history, so ignore a value that is
            // already showing: a two-way binding echoes every keystroke back here.
            if (string.Equals(value ?? string.Empty, _textEditor.Text, StringComparison.Ordinal))
            {
                return;
            }

            if (_reportingScript)
            {
                ReplaceScriptAfterEdit(value ?? string.Empty);
                return;
            }

            CloseCompletionWindow();
            CancelCompletion();
            CancelCallTip();
            _textEditor.Text = value ?? string.Empty;
        }
    }

    /// <summary>
    /// Sets the text once the edit now being reported has finished. A bound view model that
    /// adjusts the text does so from inside that edit, when the document cannot be replaced.
    /// </summary>
    private void ReplaceScriptAfterEdit(string script)
    {
        var documentVersion = _documentVersion;

        Dispatcher.UIThread.Post(() =>
        {
            // A later edit has been reported in its turn, so this answer is out of date.
            if (_disposed || documentVersion != _documentVersion)
            {
                return;
            }

            var caret = _textEditor.CaretOffset;
            Script = script;
            _textEditor.CaretOffset = Math.Min(caret, _textEditor.Document.TextLength);
        });
    }

    /// <summary>
    /// Applies a value arriving through the property system. A binding can outlive the editor, so
    /// a late update is ignored here rather than throwing into the view model that raised it.
    /// </summary>
    private void SetFromProperty(Action set)
    {
        if (!_disposed)
        {
            set();
        }
    }

    /// <inheritdoc/>
    public bool HasErrors => _currentDiagnostics.Any(d => d.Severity == DiagnosticSeverity.Error);

    /// <inheritdoc/>
    public IReadOnlyList<Diagnostic> CurrentDiagnostics => _currentDiagnostics;

    /// <inheritdoc/>
    public ExecutableScript? CurrentCompiledScript => _currentCompiledScript;

    /// <inheritdoc/>
    public EditorManager? Manager => _manager;

    /// <summary>
    /// Compiles the current script and returns the result.
    /// </summary>
    /// <returns>The compiled script, ready to run.</returns>
    /// <exception cref="InvalidOperationException">Thrown when <see cref="Environment"/> has not been set.</exception>
    public Task<ExecutableScript> CompileAsync()
    {
        return CompileAsync(CancellationToken.None);
    }

    /// <summary>
    /// Compiles the current script and returns the result.
    /// </summary>
    /// <param name="cancellationToken">A token that abandons the compilation.</param>
    /// <returns>The compiled script, ready to run.</returns>
    /// <exception cref="InvalidOperationException">Thrown when <see cref="Environment"/> has not been set.</exception>
    /// <exception cref="ObjectDisposedException">Thrown when the editor is disposed before compilation finishes.</exception>
    public async Task<ExecutableScript> CompileAsync(CancellationToken cancellationToken)
    {
        // No ConfigureAwait(false) here: the editor's state must be read on the UI thread.
        while (true)
        {
            ThrowIfDisposed();

            var manager = _manager ??
                throw new InvalidOperationException($"{nameof(Environment)} must be set before compiling.");
            var stateVersion = _editorStateVersion;
            var documentVersion = _documentVersion;

            try
            {
                // The debounced passes may not have caught up with the text on screen yet.
                await EnsureManagerDocumentCurrentAsync(cancellationToken);
                var compiled = await manager.CompileAsync(cancellationToken);

                if (stateVersion == _editorStateVersion)
                {
                    if (documentVersion == _documentVersion)
                    {
                        _currentCompiledScript = compiled;
                    }

                    return compiled;
                }
            }
            catch (ObjectDisposedException) when (stateVersion != _editorStateVersion)
            {
            }

            // The environment was replaced meanwhile, so compile again with the new one. If the
            // editor was disposed instead, the check at the top of the loop throws.
        }
    }

    // ── Word wrap ────────────────────────────────────────────────────────────

    /// <summary>
    /// Gets or sets whether lines too long for the editor continue on the next row. When
    /// <see langword="false"/>, they run past the edge and the editor scrolls sideways. The script
    /// text is the same either way. The default is <see langword="true"/>.
    /// </summary>
    public bool WordWrap
    {
        get => GetValue(WordWrapProperty);
        set => SetValue(WordWrapProperty, value);
    }

    // ── Theming ──────────────────────────────────────────────────────────────

    /// <summary>
    /// Gets or sets an explicit colour theme for the editor surface. When <see langword="null"/>
    /// (the default), the editor follows the Avalonia theme variant it is displayed under, using
    /// <see cref="EditorTheme.Dark"/> for a dark variant and <see cref="EditorTheme.Light"/> otherwise.
    /// </summary>
    public EditorTheme? ColorTheme
    {
        get => _theme;
        set
        {
            _theme = value;
            ApplyTheme();
        }
    }

    /// <summary>
    /// Gets the theme currently applied to the editor surface: <see cref="ColorTheme"/> if set,
    /// otherwise the theme matching the active Avalonia theme variant.
    /// </summary>
    public EditorTheme EffectiveTheme =>
        _theme ?? (ActualThemeVariant == ThemeVariant.Dark ? EditorTheme.Dark : EditorTheme.Light);

    private void ApplyTheme()
    {
        var theme = EffectiveTheme;
        var textArea = _textEditor.TextArea;
        var textView = textArea.TextView;

        _textEditor.Background = theme.Background.ToBrush();
        _textEditor.Foreground = theme.Foreground.ToBrush();
        _textEditor.LineNumbersForeground = theme.FoldMarginForeground.ToBrush();

        textArea.CaretBrush = theme.Foreground.ToBrush();
        textArea.SelectionBrush = theme.SelectionBackground.ToBrush();
        textArea.SelectionForeground = theme.SelectionForeground.ToBrush();
        textArea.SelectionBorder = null;

        textView.CurrentLineBackground = theme.CaretLineBackground.ToBrush();
        textView.CurrentLineBorder = new ImmutablePen(theme.CaretLineBackground.ToBrush());

        _colorizer.SetTheme(theme);
        ApplyHoverTheme(theme);
        _diagnosticRenderer.SetTheme(theme);

        if (_completionWindow is not null)
        {
            ApplyCompletionTheme(_completionWindow, theme);
        }

        if (_callTipWindow is not null)
        {
            ApplyCallTipTheme(_callTipWindow, theme);
        }

        textView.Redraw();

        EffectiveThemeChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Raised whenever the editor (re)applies its theme — a <see cref="ColorTheme"/> change or a
    /// theme-variant change — so views beside it (the docs panel) can recolour to match.
    /// </summary>
    internal event EventHandler? EffectiveThemeChanged;

    // ── Live analysis ────────────────────────────────────────────────────────

    private void OnTextChanged(object? sender, EventArgs e)
    {
        if (_disposed)
        {
            return;
        }

        _documentVersion++;
        _currentCompiledScript = null;

        // Whatever the hover popup describes may no longer be there.
        CloseHover();

        Restart(_syntacticTimer);
        Restart(_fullPassTimer);

        // Last, because a bound view model may respond by setting Script again.
        var previous = _reportedScript;
        _reportedScript = Script;
        _reportingScript = true;

        try
        {
            RaisePropertyChanged(ScriptProperty, previous, _reportedScript);
        }
        finally
        {
            _reportingScript = false;
        }
    }

    private async void OnSyntacticTimerTick(object? sender, EventArgs e)
    {
        _syntacticTimer.Stop();

        if (_colouredDocumentVersion != _documentVersion)
        {
            await PerformSyntacticPassAsync();
        }
    }

    private async void OnFullPassTimerTick(object? sender, EventArgs e)
    {
        _fullPassTimer.Stop();

        if (_analysedDocumentVersion != _documentVersion)
        {
            await PerformFullPassAsync();
        }
    }

    /// <summary>
    /// Runs the cheap syntax-only classification pass and repaints colour from it.
    /// </summary>
    private async Task PerformSyntacticPassAsync()
    {
        // Skip while the full pass runs: it is about to produce strictly better colouring, and
        // both mutating the manager's context concurrently is unsafe. The finally block re-queues.
        if (_manager is null || _disposed || _syntacticPassInProgress || _analysisInProgress)
        {
            return;
        }

        var manager = _manager;
        var stateVersion = _editorStateVersion;
        var documentVersion = _documentVersion;
        var script = Script;

        CancelAndDispose(ref _syntacticCts);
        _syntacticCts = new CancellationTokenSource();
        var ct = _syntacticCts.Token;

        _syntacticPassInProgress = true;

        try
        {
            await EnsureManagerDocumentCurrentAsync(ct);

            if (!IsCurrent(documentVersion, stateVersion))
            {
                return;
            }

            var result = await manager.ApplySyntacticPassAsync(script, ct);

            if (!IsCurrent(documentVersion, stateVersion) || _analysedDocumentVersion == documentVersion)
            {
                return;
            }

            _colorizer.SetClassifications(result.Classifications);
            _textEditor.TextArea.TextView.Redraw();
            _colouredDocumentVersion = documentVersion;
        }
        catch (OperationCanceledException)
        {
        }
        catch (ObjectDisposedException) when (!IsCurrent(documentVersion, stateVersion))
        {
        }
        finally
        {
            _syntacticPassInProgress = false;

            if (!_disposed && _colouredDocumentVersion != _documentVersion && !_syntacticTimer.IsEnabled)
            {
                _syntacticTimer.Start();
            }
        }
    }

    /// <summary>
    /// Runs the full analysis pass, then applies diagnostics and semantic colouring and raises events.
    /// </summary>
    private async Task PerformFullPassAsync()
    {
        if (_manager is null || _disposed || _analysisInProgress)
        {
            return;
        }

        var manager = _manager;
        var stateVersion = _editorStateVersion;
        var documentVersion = _documentVersion;
        var script = Script;

        CancelAndDispose(ref _analysisCts);
        _analysisCts = new CancellationTokenSource();
        var ct = _analysisCts.Token;

        _analysisInProgress = true;

        try
        {
            await EnsureManagerDocumentCurrentAsync(ct);

            if (!IsCurrent(documentVersion, stateVersion))
            {
                return;
            }

            // Runs on the thread pool inside EditorManager; resumes here on the UI thread.
            await manager.ApplyScript(script, ct);

            if (!IsCurrent(documentVersion, stateVersion))
            {
                return;
            }

            _currentDiagnostics = manager.LastDiagnostics;
            _analysedDocumentVersion = documentVersion;
            _colouredDocumentVersion = documentVersion;

            _colorizer.SetClassifications(manager.LastClassifications);
            _diagnosticRenderer.SetDiagnostics(_currentDiagnostics, _textEditor.Document.TextLength);
            _textEditor.TextArea.TextView.Redraw();

            DiagnosticsUpdated?.Invoke(this, new DiagnosticsUpdatedEventArgs(_currentDiagnostics));
            ScriptChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (OperationCanceledException)
        {
        }
        catch (ObjectDisposedException) when (!IsCurrent(documentVersion, stateVersion))
        {
        }
        finally
        {
            _analysisInProgress = false;

            // A superseded pass leaves the document unanalysed, so queue another one.
            if (!_disposed && _analysedDocumentVersion != _documentVersion && !_fullPassTimer.IsEnabled)
            {
                _fullPassTimer.Start();
            }
        }
    }

    /// <summary>
    /// Removes the results of the last analysis, for when there is no environment to analyse with.
    /// </summary>
    private void ClearAnalysis()
    {
        _currentDiagnostics = [];
        _colorizer.SetClassifications([]);
        _diagnosticRenderer.SetDiagnostics([], _textEditor.Document.TextLength);
        _textEditor.TextArea.TextView.Redraw();
        DiagnosticsUpdated?.Invoke(this, new DiagnosticsUpdatedEventArgs(_currentDiagnostics));
    }

    private bool IsCurrent(int documentVersion, int stateVersion)
    {
        return !_disposed && documentVersion == _documentVersion && stateVersion == _editorStateVersion;
    }

    // ── Lifetime ─────────────────────────────────────────────────────────────

    /// <summary>
    /// Stops live analysis and releases the Roslyn workspace.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _editorStateVersion++;

        _syntacticTimer.Stop();
        _fullPassTimer.Stop();
        CancelPendingPasses();

        _textEditor.TextChanged -= OnTextChanged;
        DetachHover();
        DetachCompletion();
        DetachCallTips();
        DetachHelp();

        _manager?.Dispose();
        _manager = null;

        GC.SuppressFinalize(this);
    }

    private void CancelPendingPasses()
    {
        CancelAndDispose(ref _syntacticCts);
        CancelAndDispose(ref _analysisCts);

        _completionTimer.Stop();
        CancelAndDispose(ref _completionCts);
        CloseCompletionWindow();

        CancelCallTip();
        CloseHover();
    }

    private static void CancelAndDispose(ref CancellationTokenSource? cts)
    {
        cts?.Cancel();
        cts?.Dispose();
        cts = null;
    }

    private static void Restart(DispatcherTimer timer)
    {
        timer.Stop();
        timer.Start();
    }

    private void ThrowIfDisposed()
    {
        if (_disposed)
        {
            throw new ObjectDisposedException(nameof(AvaloniaScriptEditor));
        }
    }
}
