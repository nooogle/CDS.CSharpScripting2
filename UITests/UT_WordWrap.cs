using AwesomeAssertions;
using CDS.CSharpScript2.ScintillaEditor;
using System.Windows.Forms;

namespace UITests;

/// <summary>
/// Hosts the WinForms controls directly to check word wrap. Scintilla does not report its rows
/// through UI Automation, so driving the sample app could not tell whether a line had wrapped.
/// </summary>
[TestClass]
public class UT_WordWrap
{
    private static readonly string s_longLine =
        "    var total = " + string.Join(" + ", Enumerable.Range(1000, 60)) + ";";

    [TestMethod]
    public void WordWrap_ByDefault_WrapsTheScriptAndTheOutput()
    {
        RunWithPanel((panel, scintilla, output) =>
        {
            panel.WordWrap.Should().BeTrue();
            scintilla.Lines[0].WrapCount.Should().BeGreaterThan(1);
            RowsIn(output).Should().BeGreaterThan(1);
        });
    }

    [TestMethod]
    public void WordWrap_TurnedOffAndOn_ChangesBothWithoutChangingTheScript()
    {
        RunWithPanel((panel, scintilla, output) =>
        {
            panel.WordWrap = false;
            Application.DoEvents();

            panel.WordWrap.Should().BeFalse();
            scintilla.Lines[0].WrapCount.Should().Be(1);
            RowsIn(output).Should().Be(1);

            panel.WordWrap = true;
            Application.DoEvents();

            scintilla.Lines[0].WrapCount.Should().BeGreaterThan(1);
            RowsIn(output).Should().BeGreaterThan(1);
            panel.API.Script.Should().Be(s_longLine);
        });
    }

    [TestMethod]
    public void WordWrap_SetOnTheEditorOnly_LeavesTheOutputWrapped()
    {
        RunWithPanel((panel, scintilla, output) =>
        {
            panel.Editor.WordWrap = false;
            Application.DoEvents();

            panel.WordWrap.Should().BeFalse();
            scintilla.Lines[0].WrapCount.Should().Be(1);
            RowsIn(output).Should().BeGreaterThan(1);
        });
    }

    [TestMethod]
    public void HomeAndEnd_OnAWrappedRow_StopAtItsEndsFirst()
    {
        RunWithPanel((_, scintilla, _) =>
        {
            const int indent = 4;
            var middle = s_longLine.Length / 2;
            scintilla.GotoPosition(middle);

            PressKey(scintilla, Keys.End);
            var rowEnd = scintilla.CurrentPosition;
            rowEnd.Should().BeInRange(middle + 1, s_longLine.Length - 1, "the line ends on a later row");

            PressKey(scintilla, Keys.Home);
            scintilla.CurrentPosition.Should().BeInRange(indent + 1, middle, "the line starts on an earlier row");

            PressKey(scintilla, Keys.Home);
            scintilla.CurrentPosition.Should().Be(indent, "a second press goes on to the start of the line");
        });
    }

    // Sent to the control rather than typed, so it cannot go to another window.
    private static void PressKey(Control control, Keys key) => SendMessage(control.Handle, 0x0100, (IntPtr)key, IntPtr.Zero);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

    private static int RowsIn(RichTextBox output) => output.GetLineFromCharIndex(s_longLine.Length - 1) + 1;

    private static void RunWithPanel(Action<ScriptEditorPanel, ScintillaNET.Scintilla, RichTextBox> test)
    {
        StaThreadRunner.Run(() =>
        {
            using var form = new Form { ClientSize = new System.Drawing.Size(500, 400) };
            using var panel = new ScriptEditorPanel { Dock = DockStyle.Fill };
            form.Controls.Add(panel);
            form.Show();
            panel.API.Script = s_longLine;
            panel.Output.Append(s_longLine);
            Application.DoEvents();

            test(
                panel,
                panel.Editor.Controls.OfType<ScintillaNET.Scintilla>().Single(),
                panel.Output.Controls.OfType<RichTextBox>().Single());
        });
    }
}
