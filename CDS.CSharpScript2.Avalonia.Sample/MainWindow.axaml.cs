using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Styling;
using CDS.CSharpScript2.Editors;
using Microsoft.CodeAnalysis;

namespace CDS.CSharpScript2.Avalonia.Sample;

/// <summary>
/// A small script-editing window. Start with the constructor: it is all the editor needs.
/// </summary>
public partial class MainWindow : Window
{
    private const int MaxOutputLength = 20_000;

    private readonly ScriptGlobals _globals = new();
    private readonly ScriptRunner _runner;

    public MainWindow()
    {
        InitializeComponent();

        SetUpEditor();
        SetUpDocsPanel();

        _runner = new ScriptRunner(ScriptEditor, AppendOutput);

        ExamplesBox.ItemsSource = ExampleScript.All;
        ExamplesBox.SelectedIndex = 0;
    }

    // ── Setting up the controls ──────────────────────────────────────────────

    private void SetUpEditor()
    {
        // The environment decides what scripts can use. Default gives them only the basics
        // (the System namespace and Console), so add LINQ, and our own ScriptGlobals.
        // Setting it switches on completion, error checking and the rest.
        ScriptEditor.Environment = ScriptEnvironment.Default
            .WithAdditionalNamespaceName("System.Linq")
            .WithAdditionalReferenceForType(typeof(Enumerable))
            .WithGlobalType<ScriptGlobals>();

        // Raised shortly after the user stops typing.
        ScriptEditor.DiagnosticsUpdated += OnDiagnosticsUpdated;

        // The editor holds compiler resources, so release them with the window.
        Closed += (_, _) => ScriptEditor.Dispose();
    }

    private void SetUpDocsPanel()
    {
        // F1 in the editor asks for the panel. It never shows or hides itself: that is up to the
        // app, so it can live in a column (as here), a tab or a separate window.
        DocsPanel.Editor = ScriptEditor;
        DocsPanel.ShowRequested += (_, _) => DocsPanel.IsVisible = true;
        DocsPanel.CloseRequested += (_, _) => DocsPanel.IsVisible = false;
    }

    // ── Running the script ───────────────────────────────────────────────────

    private async void OnRunClick(object? sender, RoutedEventArgs e)
    {
        // The menu item and its F5 shortcut are disabled too, so a script cannot be run twice at once.
        RunButton.IsEnabled = RunMenuItem.IsEnabled = false;
        OutputBox.Text = string.Empty;
        BottomTabs.SelectedItem = OutputTab;

        try
        {
            _globals.Message = null;

            if (await _runner.RunAsync(_globals))
            {
                // Read back what the script left in the globals object.
                if (_globals.Message is { } message)
                {
                    AppendOutput($"Message from the script: {message}\n");
                }

                AppendOutput("Finished.\n");
            }
        }
        catch (Exception ex)
        {
            AppendOutput($"Error: {ex.Message}\n");
        }
        finally
        {
            RunButton.IsEnabled = RunMenuItem.IsEnabled = true;
        }
    }

    private void AppendOutput(string text)
    {
        // A TextBox slows down as its text grows, so keep only the most recent output.
        var output = OutputBox.Text + text;
        OutputBox.Text = output.Length > MaxOutputLength ? output[^MaxOutputLength..] : output;
        OutputBox.CaretIndex = OutputBox.Text.Length;
    }

    // ── Showing errors and warnings ──────────────────────────────────────────

    private void OnDiagnosticsUpdated(object? sender, DiagnosticsUpdatedEventArgs e)
    {
        var problems = e.Diagnostics
            .Where(d => d.Severity is DiagnosticSeverity.Error or DiagnosticSeverity.Warning)
            .OrderBy(d => d.Location.SourceSpan.Start)
            .ToList();

        var errors = problems.Count(d => d.Severity == DiagnosticSeverity.Error);
        var warnings = problems.Count - errors;

        ProblemsList.ItemsSource = problems.Select(FormatDiagnostic).ToList();
        ProblemsTab.Header = problems.Count == 0 ? "Problems" : $"Problems ({problems.Count})";
        StatusText.Text = problems.Count == 0
            ? "No problems"
            : $"{errors} error(s), {warnings} warning(s)";
    }

    private static string FormatDiagnostic(Diagnostic diagnostic)
    {
        // Roslyn counts lines and columns from 0; people count from 1.
        var position = diagnostic.Location.GetLineSpan().StartLinePosition;
        var severity = diagnostic.Severity == DiagnosticSeverity.Error ? "error" : "warning";
        return $"({position.Line + 1},{position.Character + 1}) {severity} {diagnostic.Id}: {diagnostic.GetMessage()}";
    }

    // ── Toolbar and menus ────────────────────────────────────────────────────

    private void OnExampleSelected(object? sender, SelectionChangedEventArgs e)
    {
        if (ExamplesBox.SelectedItem is ExampleScript example)
        {
            ScriptEditor.Script = example.Code;
        }
    }

    private void OnDocsClick(object? sender, RoutedEventArgs e)
    {
        // The same as pressing F1 in the editor.
        ScriptEditor.RequestHelp();
    }

    private void OnWordWrapClick(object? sender, RoutedEventArgs e)
    {
        ScriptEditor.WordWrap = WordWrapItem.IsChecked;
        OutputBox.TextWrapping = WordWrapItem.IsChecked ? TextWrapping.Wrap : TextWrapping.NoWrap;
    }

    private void OnThemeSystemClick(object? sender, RoutedEventArgs e)
    {
        SetTheme(ThemeVariant.Default);
    }

    private void OnThemeLightClick(object? sender, RoutedEventArgs e)
    {
        SetTheme(ThemeVariant.Light);
    }

    private void OnThemeDarkClick(object? sender, RoutedEventArgs e)
    {
        SetTheme(ThemeVariant.Dark);
    }

    private static void SetTheme(ThemeVariant variant)
    {
        // The editor and docs panel follow the app's theme, so there is nothing to set on them.
        Application.Current!.RequestedThemeVariant = variant;
    }

    private void OnExitClick(object? sender, RoutedEventArgs e)
    {
        Close();
    }
}
