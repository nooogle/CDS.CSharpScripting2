using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Completion;
using System.Collections.Immutable;

namespace CDS.CSharpScript2.Editors;

/// <summary>
/// Orchestrates Roslyn analysis and compilation for an embedded script editor.
/// Each editor control owns one instance; host applications access this via
/// <see cref="IScriptEditor.Manager"/> only when advanced APIs are needed.
/// </summary>
/// <remarks>
/// This class is not thread-safe. All methods must be called from a single thread
/// (typically the UI thread). Dispose when the owning editor is disposed.
/// <para>
/// That contract covers this class's own mutable state only. The Roslyn analysis itself is
/// dispatched to the thread pool, because <see cref="Microsoft.CodeAnalysis.Solution"/> and
/// <see cref="Document"/> are immutable snapshots and safe to analyse from any thread. Callers
/// stay on their own synchronisation context across the await.
/// </para>
/// </remarks>
public class EditorManager : IDisposable, Documentation.IDocPageSource
{
    private ScriptContext? _context;
    private Task<ScriptContext>? _contextCreation;
    private ExecutableScript? _cachedExecutableScript;
    private bool _disposed;

    // Guards the fields above: requests resume on pool threads, possibly together.
    private readonly object _sync = new();

    // Requests that set the script are numbered as they arrive, so that one overtaken while the
    // workspace was being built cannot put back older text.
    private int _lastScriptRequest;
    private int _appliedScriptRequest;

    private readonly ScriptEnvironment _environment;

    private ImmutableArray<Diagnostic> _lastDiagnostics = [];
    private IReadOnlyList<Classification.ClassifiedSymbol> _lastClassifications = [];
    private IReadOnlyList<Folding.FoldSpan> _lastFoldSpans = [];

    /// <summary>True once the script context has been initialised (after the first <see cref="ApplyScript(string, CancellationToken)"/> call).</summary>
    public bool IsReady => _context != null;

    /// <summary>Diagnostics from the most recent <see cref="ApplyScript(string, CancellationToken)"/> call.</summary>
    public ImmutableArray<Diagnostic> LastDiagnostics => _lastDiagnostics;

    /// <summary>Classifications from the most recent <see cref="ApplyScript(string, CancellationToken)"/> call.</summary>
    public IReadOnlyList<Classification.ClassifiedSymbol> LastClassifications => _lastClassifications;

    /// <summary>Foldable ranges from the most recent <see cref="ApplyScript(string, CancellationToken)"/> call.</summary>
    public IReadOnlyList<Folding.FoldSpan> LastFoldSpans => _lastFoldSpans;

    /// <summary>Initialises a new manager for the given scripting environment.</summary>
    public EditorManager(ScriptEnvironment environment)
    {
        _environment = environment;
    }

    /// <summary>
    /// Analyses the script text and stores fresh diagnostics and classifications.
    /// Awaiting this method returns on the calling synchronisation context, so
    /// callers on the UI thread remain on the UI thread after the await.
    /// Does NOT compile for execution — call <see cref="CompileAsync(CancellationToken)"/> explicitly.
    /// </summary>
    public Task ApplyScript(string script) => ApplyScript(script, CancellationToken.None);

    /// <summary>
    /// Analyses the script text and stores fresh diagnostics and classifications.
    /// Awaiting this method returns on the calling synchronisation context, so
    /// callers on the UI thread remain on the UI thread after the await.
    /// Does NOT compile for execution — call <see cref="CompileAsync(CancellationToken)"/> explicitly.
    /// </summary>
    /// <param name="script">The script text to analyse.</param>
    /// <param name="cancellationToken">A token that abandons a pass superseded by a newer edit.</param>
    /// <remarks>
    /// A cancelled pass leaves <see cref="LastDiagnostics"/> and <see cref="LastClassifications"/>
    /// untouched: both are assigned only once the whole pass has succeeded, so a caller can never
    /// observe diagnostics from one revision of the script alongside classifications from another.
    /// The document itself is still advanced to <paramref name="script"/>, since the next request
    /// should build on the latest text regardless.
    /// </remarks>
    public async Task ApplyScript(string script, CancellationToken cancellationToken)
    {
        var request = Interlocked.Increment(ref _lastScriptRequest);
        await EnsureContext(cancellationToken).ConfigureAwait(false);
        SetScript(script, request);

        var result = await RunAnalysisAsync(
            async analyser => (
                Diagnostics: await analyser.GetDiagnosticsAsync(cancellationToken).ConfigureAwait(false),
                Classifications: await analyser.GetClassificationsAsync(cancellationToken).ConfigureAwait(false),
                FoldSpans: await analyser.GetFoldSpansAsync(cancellationToken).ConfigureAwait(false)),
            cancellationToken).ConfigureAwait(false);

        _lastDiagnostics = result.Diagnostics;
        _lastClassifications = result.Classifications;
        _lastFoldSpans = result.FoldSpans;
    }

    /// <summary>
    /// Compiles the current script and returns the result ready for execution.
    /// The result is cached and reused on subsequent calls until the script changes.
    /// </summary>
    public async Task<ExecutableScript> CompileAsync(CancellationToken cancellationToken = default)
    {
        await EnsureContext(cancellationToken).ConfigureAwait(false);

        ScriptContext context;
        lock (_sync)
        {
            if (_cachedExecutableScript is not null)
            {
                return _cachedExecutableScript;
            }

            context = GetContext();
        }

        var compiled = await new ScriptExecutor(context).CompileAsync(cancellationToken).ConfigureAwait(false);

        lock (_sync)
        {
            // The script may have changed while this compiled; if so it is not the current result.
            if (ReferenceEquals(_context, context))
            {
                _cachedExecutableScript = compiled;
            }
        }

        return compiled;
    }

    /// <summary>
    /// Updates the Roslyn workspace document to reflect the latest script text without running
    /// diagnostics or classification. Call this before requesting completions to keep the
    /// document current while avoiding the cost of a full analysis pass.
    /// </summary>
    public Task UpdateScriptDocumentAsync(string script)
        => UpdateScriptDocumentAsync(script, CancellationToken.None);

    /// <summary>
    /// Updates the Roslyn workspace document to reflect the latest script text without running
    /// diagnostics or classification. Call this before requesting completions to keep the
    /// document current while avoiding the cost of a full analysis pass.
    /// </summary>
    /// <param name="script">The script text to apply.</param>
    /// <param name="cancellationToken">A token that abandons the initial workspace build.</param>
    public async Task UpdateScriptDocumentAsync(string script, CancellationToken cancellationToken)
    {
        var request = Interlocked.Increment(ref _lastScriptRequest);
        await EnsureContext(cancellationToken).ConfigureAwait(false);
        SetScript(script, request);
    }

    /// <summary>Returns code completion suggestions at the given cursor position.</summary>
    public Task<IEnumerable<CompletionItem>> GetAutoCompletions(int cursorPosition)
        => GetAutoCompletions(cursorPosition, CancellationToken.None);

    /// <summary>Returns code completion suggestions at the given cursor position.</summary>
    /// <param name="cursorPosition">The caret offset within the script.</param>
    /// <param name="cancellationToken">A token that abandons a request the caret has moved past.</param>
    public async Task<IEnumerable<CompletionItem>> GetAutoCompletions(
        int cursorPosition,
        CancellationToken cancellationToken)
    {
        await EnsureContext(cancellationToken).ConfigureAwait(false);
        return await RunAnalysisAsync(
            a => a.GetCompletionsAsync(cursorPosition, cancellationToken),
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Returns Roslyn's description of a completion item — its signature followed by the
    /// XML-doc summary — or <see langword="null"/> if it has none.
    /// </summary>
    /// <param name="item">An item returned by <see cref="GetAutoCompletions(int, CancellationToken)"/>.</param>
    public Task<CompletionDescription?> GetCompletionDescriptionAsync(CompletionItem item)
        => GetCompletionDescriptionAsync(item, CancellationToken.None);

    /// <summary>
    /// Returns Roslyn's description of a completion item — its signature followed by the
    /// XML-doc summary — or <see langword="null"/> if it has none.
    /// </summary>
    /// <param name="item">An item returned by <see cref="GetAutoCompletions(int, CancellationToken)"/>.</param>
    /// <param name="cancellationToken">A token that abandons a request the selection has moved past.</param>
    /// <exception cref="OperationCanceledException">The request was cancelled.</exception>
    public async Task<CompletionDescription?> GetCompletionDescriptionAsync(
        CompletionItem item,
        CancellationToken cancellationToken)
    {
        await EnsureContext(cancellationToken).ConfigureAwait(false);
        return await RunAnalysisAsync(
            a => a.GetCompletionDescriptionAsync(item, cancellationToken),
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Returns compact information about the symbol at the given position — what it is and a
    /// one-paragraph summary — for a hover popup, or <see langword="null"/> when there is no
    /// symbol there.
    /// </summary>
    /// <param name="position">The offset within the script.</param>
    public Task<APIInfo.QuickInfo?> GetQuickInfoAsync(int position)
        => GetQuickInfoAsync(position, CancellationToken.None);

    /// <summary>
    /// Returns compact information about the symbol at the given position — what it is and a
    /// one-paragraph summary — for a hover popup, or <see langword="null"/> when there is no
    /// symbol there.
    /// </summary>
    /// <param name="position">The offset within the script.</param>
    /// <param name="cancellationToken">A token that abandons a request the pointer has moved past.</param>
    /// <exception cref="OperationCanceledException">The request was cancelled.</exception>
    public async Task<APIInfo.QuickInfo?> GetQuickInfoAsync(int position, CancellationToken cancellationToken)
    {
        await EnsureContext(cancellationToken).ConfigureAwait(false);
        return await RunAnalysisAsync(
            a => a.GetQuickInfoAsync(position, cancellationToken),
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Builds the documentation page for the symbol at the given position, or <see langword="null"/> when there is none.</summary>
    /// <param name="position">The offset within the script.</param>
    public Task<Documentation.DocPage?> GetDocPageAsync(int position)
        => GetDocPageAsync(position, CancellationToken.None);

    /// <summary>Builds the documentation page for the symbol at the given position, or <see langword="null"/> when there is none.</summary>
    /// <param name="position">The offset within the script.</param>
    /// <param name="cancellationToken">A token that abandons the request.</param>
    /// <exception cref="OperationCanceledException">The request was cancelled.</exception>
    public async Task<Documentation.DocPage?> GetDocPageAsync(int position, CancellationToken cancellationToken)
    {
        await EnsureContext(cancellationToken).ConfigureAwait(false);
        return await RunAnalysisAsync(
            a => a.GetDocPageAsync(position, cancellationToken),
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Builds the documentation page for a link target, or the unavailable page when it no longer resolves.</summary>
    /// <param name="target">The target to resolve.</param>
    public Task<Documentation.DocPage?> GetDocPageAsync(Documentation.DocTarget target)
        => GetDocPageAsync(target, CancellationToken.None);

    /// <summary>Builds the documentation page for a link target, or the unavailable page when it no longer resolves.</summary>
    /// <param name="target">The target to resolve.</param>
    /// <param name="cancellationToken">A token that abandons the request.</param>
    /// <exception cref="OperationCanceledException">The request was cancelled.</exception>
    public async Task<Documentation.DocPage?> GetDocPageAsync(Documentation.DocTarget target, CancellationToken cancellationToken)
    {
        await EnsureContext(cancellationToken).ConfigureAwait(false);
        return await RunAnalysisAsync(
            a => a.GetDocPageAsync(target, cancellationToken),
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Returns API info (type, overloads, XML docs) at the given cursor position.</summary>
    public Task<APIInfo.APIInfoResult?> GetAPIInfo(int cursorPosition)
        => GetAPIInfo(cursorPosition, CancellationToken.None);

    /// <summary>Returns API info (type, overloads, XML docs) at the given cursor position.</summary>
    /// <param name="cursorPosition">The caret offset within the script.</param>
    /// <param name="cancellationToken">A token that abandons a request the pointer has moved past.</param>
    public async Task<APIInfo.APIInfoResult?> GetAPIInfo(
        int cursorPosition,
        CancellationToken cancellationToken)
    {
        await EnsureContext(cancellationToken).ConfigureAwait(false);
        return await RunAnalysisAsync(
            a => a.GetAPIInfoAsync(cursorPosition, cancellationToken),
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Returns the active argument index and opening-paren position when the cursor
    /// sits inside a method or indexer argument list; otherwise returns <see langword="null"/>.
    /// </summary>
    public Task<APIInfo.CallTipContext?> GetCallTipContext(int cursorPosition)
        => GetCallTipContext(cursorPosition, CancellationToken.None);

    /// <summary>
    /// Returns the active argument index and opening-paren position when the cursor
    /// sits inside a method or indexer argument list; otherwise returns <see langword="null"/>.
    /// </summary>
    /// <param name="cursorPosition">The caret offset within the script.</param>
    /// <param name="cancellationToken">A token that abandons a request the caret has moved past.</param>
    public async Task<APIInfo.CallTipContext?> GetCallTipContext(
        int cursorPosition,
        CancellationToken cancellationToken)
    {
        await EnsureContext(cancellationToken).ConfigureAwait(false);
        return await RunAnalysisAsync(
            a => a.GetCallTipContextAsync(cursorPosition, cancellationToken),
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Returns the syntax tree for the current script.</summary>
    public Task<SyntaxTree?> GetSyntaxTreeAsync() => GetSyntaxTreeAsync(CancellationToken.None);

    /// <summary>Returns the syntax tree for the current script.</summary>
    /// <param name="cancellationToken">A token that abandons the request.</param>
    public async Task<SyntaxTree?> GetSyntaxTreeAsync(CancellationToken cancellationToken)
    {
        await EnsureContext(cancellationToken).ConfigureAwait(false);
        return await RunAnalysisAsync(
            a => a.GetSyntaxTreeAsync(cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Returns the semantic model for the current script.</summary>
    public Task<SemanticModel?> GetSemanticModelAsync() => GetSemanticModelAsync(CancellationToken.None);

    /// <summary>Returns the semantic model for the current script.</summary>
    /// <param name="cancellationToken">A token that abandons the request.</param>
    public async Task<SemanticModel?> GetSemanticModelAsync(CancellationToken cancellationToken)
    {
        await EnsureContext(cancellationToken).ConfigureAwait(false);
        return await RunAnalysisAsync(
            a => a.GetSemanticModelAsync(cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Applies the given script text and returns syntax-only classifications and fold spans for
    /// it, without running diagnostics or semantic analysis.
    /// </summary>
    /// <param name="script">The script text to apply.</param>
    /// <param name="cancellationToken">A token that abandons a pass superseded by a newer edit.</param>
    /// <remarks>
    /// The cheap half of a two-tier scheme: fast enough to run while the user types, so newly
    /// typed code is coloured and folded immediately rather than waiting for the debounced
    /// <see cref="ApplyScript(string, CancellationToken)"/> pass. Identifiers come back unresolved and are refined
    /// when that pass lands. Does not touch <see cref="LastDiagnostics"/>, <see cref="LastClassifications"/>,
    /// or <see cref="LastFoldSpans"/>, which continue to describe the last full pass.
    /// </remarks>
    public async Task<SyntacticPassResult> ApplySyntacticPassAsync(
        string script,
        CancellationToken cancellationToken)
    {
        var request = Interlocked.Increment(ref _lastScriptRequest);
        await EnsureContext(cancellationToken).ConfigureAwait(false);
        SetScript(script, request);

        return await RunAnalysisAsync(
            async analyser => new SyntacticPassResult(
                await analyser.GetSyntacticClassificationsAsync(cancellationToken).ConfigureAwait(false),
                await analyser.GetFoldSpansAsync(cancellationToken).ConfigureAwait(false)),
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Returns classified symbol spans for the current script.</summary>
    public Task<IReadOnlyList<Classification.ClassifiedSymbol>> GetClassificationsAsync()
        => GetClassificationsAsync(CancellationToken.None);

    /// <summary>Returns classified symbol spans for the current script.</summary>
    /// <param name="cancellationToken">A token that abandons the request.</param>
    public async Task<IReadOnlyList<Classification.ClassifiedSymbol>> GetClassificationsAsync(
        CancellationToken cancellationToken)
    {
        await EnsureContext(cancellationToken).ConfigureAwait(false);
        return await RunAnalysisAsync(
            a => a.GetClassificationsAsync(cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        Task<ScriptContext>? creation;

        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            creation = _contextCreation;
            _contextCreation = null;
            _context = null;
            _cachedExecutableScript = null;
        }

        // Only the context that was created owns the workspace; the ones made from it by applying
        // a script do not. It may still be being built, in which case this runs when it is ready.
        creation?.ContinueWith(
            completed => completed.Result.Dispose(),
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnRanToCompletion | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    /// <summary>
    /// Builds the workspace on first use.
    /// </summary>
    /// <remarks>
    /// Calls that overlap during start-up share one build. If each built its own, a later one
    /// would replace the context an earlier call had already put the script into, losing it.
    /// The build therefore ignores <paramref name="cancellationToken"/>, which belongs to only one
    /// of the callers; a cancelled caller throws once the build is done.
    /// </remarks>
    /// <exception cref="ObjectDisposedException">The manager has been disposed.</exception>
    private async Task EnsureContext(CancellationToken cancellationToken)
    {
        Task<ScriptContext> creation;

        lock (_sync)
        {
            ThrowIfDisposed();

            if (_context is not null)
            {
                return;
            }

            cancellationToken.ThrowIfCancellationRequested();

            if (_contextCreation is null || _contextCreation.IsFaulted)
            {
                _contextCreation = ScriptContext.CreateAsync(_environment, CancellationToken.None);
            }

            creation = _contextCreation;
        }

        var created = await creation.ConfigureAwait(false);

        lock (_sync)
        {
            ThrowIfDisposed();
            _context ??= created;
        }

        cancellationToken.ThrowIfCancellationRequested();
    }

    /// <summary>
    /// Makes <paramref name="script"/> the current text, unless a later request already has.
    /// </summary>
    private void SetScript(string script, int request)
    {
        lock (_sync)
        {
            if (request < _appliedScriptRequest)
            {
                return;
            }

            _context = GetContext().ApplyScript(script);
            _appliedScriptRequest = request;
            _cachedExecutableScript = null;
        }
    }

    private ScriptContext GetContext()
    {
        lock (_sync)
        {
            ThrowIfDisposed();
            return _context!;
        }
    }

    private void ThrowIfDisposed()
    {
        if (_disposed)
        {
            throw new ObjectDisposedException(nameof(EditorManager));
        }
    }

    /// <summary>
    /// Runs an analysis over the current context on the thread pool.
    /// </summary>
    /// <remarks>
    /// Every Roslyn call underneath completes synchronously in this workspace configuration, so
    /// without this hop the whole analysis runs inline on the caller's thread — the UI thread, for
    /// an editor, which is what made typing stutter. <c>ConfigureAwait(false)</c> does not help:
    /// it governs where a continuation resumes, not where synchronous work runs.
    /// <para>
    /// The context is captured first and handed to the pool as an immutable snapshot, so a later
    /// edit replacing <see cref="_context"/> cannot change what this pass is analysing.
    /// </para>
    /// </remarks>
    private Task<T> RunAnalysisAsync<T>(
        Func<ScriptAnalyser, Task<T>> analysis,
        CancellationToken cancellationToken)
    {
        var context = GetContext();
        return Task.Run(() => analysis(new ScriptAnalyser(context)), cancellationToken);
    }
}
