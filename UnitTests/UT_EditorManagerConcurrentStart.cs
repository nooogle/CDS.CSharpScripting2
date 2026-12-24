using AwesomeAssertions;
using CDS.CSharpScript2;
using CDS.CSharpScript2.Editors;

namespace UnitTests;

/// <summary>
/// Covers calls that overlap while the manager is still building its workspace, as happens when
/// a user acts on an editor that has only just appeared.
/// </summary>
[TestClass]
public class UT_EditorManagerConcurrentStart
{
    /// <summary>
    /// Verifies that a second call arriving during start-up does not replace the workspace the
    /// first one put the script into, which would silently lose the script.
    /// </summary>
    [TestMethod]
    public async Task OverlappingFirstCalls_KeepTheScript()
    {
        for (var attempt = 0; attempt < 10; attempt++)
        {
            using var manager = new EditorManager(ScriptEnvironment.Default);

            var update = manager.UpdateScriptDocumentAsync("6 * 7");
            var others = Enumerable.Range(0, 4).Select(_ => manager.GetSyntaxTreeAsync()).ToArray();
            await update;
            await Task.WhenAll(others);

            var script = await manager.CompileAsync();
            (await script.RunAsync<object?>()).Should().Be(42);
        }
    }

    /// <summary>
    /// Verifies that, of several updates made during start-up, the last one made wins.
    /// </summary>
    [TestMethod]
    public async Task OverlappingUpdates_LastOneWins()
    {
        for (var attempt = 0; attempt < 200; attempt++)
        {
            using var manager = new EditorManager(ScriptEnvironment.Default);

            await Task.WhenAll(
                manager.UpdateScriptDocumentAsync("1"),
                manager.UpdateScriptDocumentAsync("2"),
                manager.UpdateScriptDocumentAsync("3"));

            var tree = await manager.GetSyntaxTreeAsync();
            tree!.ToString().Should().Be("3");
        }
    }

    /// <summary>
    /// Verifies that a script edited while it was compiling is compiled again, rather than the
    /// result for the old text being returned.
    /// </summary>
    [TestMethod]
    public async Task EditDuringCompile_DoesNotLeaveOldResultCached()
    {
        for (var attempt = 0; attempt < 10; attempt++)
        {
            using var manager = new EditorManager(ScriptEnvironment.Default);
            await manager.UpdateScriptDocumentAsync("1");

            var compiling = manager.CompileAsync();
            await manager.UpdateScriptDocumentAsync("2");
            await compiling;

            var script = await manager.CompileAsync();
            (await script.RunAsync<object?>()).Should().Be(2);
        }
    }

    /// <summary>
    /// Verifies that disposing at any point during analysis gives either a result or
    /// <see cref="ObjectDisposedException"/>, which is what editors expect of a replaced manager.
    /// </summary>
    [TestMethod]
    public async Task DisposeDuringWork_OnlyThrowsObjectDisposed()
    {
        for (var attempt = 0; attempt < 60; attempt++)
        {
            var manager = new EditorManager(ScriptEnvironment.Default);
            Task[] work =
            [
                manager.ApplyScript("Console.WriteLine(1);"),
                manager.GetAutoCompletions(3),
                manager.GetQuickInfoAsync(3),
                manager.CompileAsync(),
            ];

            await Task.Delay(attempt);
            manager.Dispose();

            foreach (var task in work)
            {
                try
                {
                    await task;
                }
                catch (ObjectDisposedException)
                {
                }
            }

            var useAfterDispose = () => manager.UpdateScriptDocumentAsync("1");
            await useAfterDispose.Should().ThrowAsync<ObjectDisposedException>();
        }
    }
}
