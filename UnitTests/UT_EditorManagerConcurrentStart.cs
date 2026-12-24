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
}
