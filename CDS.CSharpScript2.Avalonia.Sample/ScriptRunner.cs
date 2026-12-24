using System;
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
        // The script may print from any thread, so each piece is passed to the UI thread.
        using var redirect = new ScriptConsoleRedirect(
            text => Dispatcher.UIThread.Post(() => write(text ?? string.Empty)));

        try
        {
            // 3. Run on a background thread, so a slow script does not freeze the window.
            var result = await Task.Run(() => script.RunAsync<object?>(globals));

            await WaitForPendingOutputAsync();

            if (result is not null)
            {
                WriteLine($"Result: {result}");
            }

            return true;
        }
        catch (Exception ex)
        {
            // The script threw. Show the message in the output like anything else it printed.
            await WaitForPendingOutputAsync();
            WriteLine($"Error: {ex.Message}");
            return false;
        }
    }

    private void WriteLine(string text)
    {
        write(text + Environment.NewLine);
    }

    // Lets output already posted to the UI thread appear before we write anything after it.
    private static async Task WaitForPendingOutputAsync()
    {
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
    }
}
