using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using AvaloniaEdit;
using AwesomeAssertions;
using CDS.CSharpScript2.AvaloniaEditor;

namespace CDS.CSharpScript2.Avalonia.UITests;

/// <summary>Covers word wrap in the editor, and the sample's switch for it.</summary>
[TestClass]
public class UT_WordWrap
{
    private static readonly string s_longLine =
        "    var total = " + string.Join(" + ", Enumerable.Range(1000, 60)) + ";";

    [TestMethod]
    public Task WordWrap_ByDefault_WrapsLongLines()
    {
        return RunWithEditorAsync(editor =>
        {
            editor.WordWrap.Should().BeTrue();
            RowsIn(editor).Should().BeGreaterThan(1);
        });
    }

    [TestMethod]
    public Task WordWrap_TurnedOffAndOn_RewrapsWithoutChangingTheScript()
    {
        return RunWithEditorAsync(editor =>
        {
            editor.WordWrap = false;
            RowsIn(editor).Should().Be(1);

            editor.WordWrap = true;
            RowsIn(editor).Should().BeGreaterThan(1);
            editor.Script.Should().Be(s_longLine);
        });
    }

    [TestMethod]
    public Task WordWrapMenuItem_Clicked_SwitchesTheEditorAndTheOutput()
    {
        return HeadlessTestSession.RunAsync(async () =>
        {
            using var driver = new SampleWindowDriver();
            var item = driver.Window.FindControl<MenuItem>("WordWrapItem")!;
            driver.Editor.WordWrap.Should().BeTrue();
            driver.Output.TextWrapping.Should().Be(TextWrapping.Wrap);

            Click((MenuItem)item.Parent!);
            await driver.WaitUntilAsync(() => item.IsEffectivelyVisible && item.Bounds.Height > 0, "the View menu to open");
            Click(item);

            await driver.WaitUntilAsync(() => !driver.Editor.WordWrap, "the editor to stop wrapping");
            item.IsChecked.Should().BeFalse();
            driver.Output.TextWrapping.Should().Be(TextWrapping.NoWrap);
        });
    }

    private static void Click(Control control)
    {
        var host = TopLevel.GetTopLevel(control)!;
        var centre = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), host)!.Value;
        host.MouseMove(centre);
        host.MouseDown(centre, MouseButton.Left);
        host.MouseUp(centre, MouseButton.Left);
    }

    private static Task RunWithEditorAsync(Action<AvaloniaScriptEditor> test)
    {
        return HeadlessTestSession.RunAsync(() =>
        {
            using var editor = new AvaloniaScriptEditor { Script = s_longLine };
            var window = new Window { Width = 400, Height = 300, Content = editor };
            window.Show();

            test(editor);

            window.Close();
            return Task.CompletedTask;
        });
    }

    private static int RowsIn(AvaloniaScriptEditor editor)
    {
        editor.UpdateLayout();
        var textView = ((TextEditor)editor.Content!).TextArea.TextView;
        textView.EnsureVisualLines();
        return textView.VisualLines[0].TextLines.Count;
    }
}
