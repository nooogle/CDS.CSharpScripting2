using System;
using System.Text;
using System.Threading.Tasks;
using Avalonia.Threading;
using CDS.CSharpScript2;
using CDS.CSharpScript2.AvaloniaEditor;
using CDS.CSharpScript2.Output;

namespace CDS.CSharpScript2.Avalonia.Sample;

/// <summary>
/// Compiles and runs the script in an editor, sending everything it prints to the app.
/// </summary>
/// <remarks>
/// Written to be copied into your own app. It needs only the editor and somewhere to write text.
/// </remarks>
/// <param name="editor">The editor holding the script.</param>
/// <param name="write">Receives output text. Always called on the UI thread.</param>
public class ScriptRunner(AvaloniaScriptEditor editor, Action<string> write)
{
    // What the script has printed but the app has not shown yet.
    private readonly StringBuilder _pending = new();

    /// <summary>
    /// Compiles the script and, if it has no errors, runs it. Call this on the UI thread.
    /// </summary>
    /// <param name="globals">
    /// The object whose members the script can use, or <see langword="null"/> for none. Its type
    /// must match the one given to <see cref="ScriptEnvironment.WithGlobalType{T}"/>.
    /// </param>
    /// <returns><see langword="true"/> if the script ran to the end.</returns>
    public async Task<bool> RunAsync(object? globals)
    {
        // 1. Compile. Errors are reported in the result, not thrown.
        var script = await editor.CompileAsync();

        if (script.HasErrors)
        {
            WriteLine("Compilation failed:");
            foreach (var message in script.CompilationOutput.Messages)
            {
                WriteLine(message);
            }

            return false;
        }

        // 2. Capture Console output. This redirects Console for the whole app until disposed.
        // The script may print from any thread, and faster than the window can draw, so collect
        // the text and show it in batches.
        using var redirect = new ScriptConsoleRedirect(Collect);
        var timer = new DispatcherTimer(
            TimeSpan.FromMilliseconds(100), DispatcherPriority.Background, (_, _) => ShowPending());
        timer.Start();

        try
        {
            // 3. Run on a background thread, so a slow script does not freeze the window.
            var result = await Task.Run(() => script.RunAsync<object?>(globals));

            ShowPending();

            if (result is not null)
            {
                WriteLine($"Result: {result}");
            }

            return true;
        }
        catch (Exception ex)
        {
            // The script threw. Show the message in the output like anything else it printed.
            ShowPending();
            WriteLine($"Error: {ex.Message}");
            return false;
        }
        finally
        {
            timer.Stop();
        }
    }

    // Called on whichever thread the script prints from.
    private void Collect(string? text)
    {
        lock (_pending)
        {
            _pending.Append(text);
        }
    }

    // Called on the UI thread.
    private void ShowPending()
    {
        string text;
        lock (_pending)
        {
            text = _pending.ToString();
            _pending.Clear();
        }

        if (text.Length > 0)
        {
            write(text);
        }
    }

    private void WriteLine(string text)
    {
        write(text + Environment.NewLine);
    }
}
