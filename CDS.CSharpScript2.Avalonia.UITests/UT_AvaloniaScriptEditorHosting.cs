using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Headless;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.Themes.Fluent2;
using Avalonia.VisualTree;
using AvaloniaEdit;
using AvaloniaEdit.Rendering;
using AwesomeAssertions;
using CDS.CSharpScript2.AvaloniaEditor;
using System.ComponentModel;

namespace CDS.CSharpScript2.Avalonia.UITests;

/// <summary>
/// Covers what a host app relies on when it puts the editor in its own window: that it appears
/// without extra theme setup, and that its properties can be bound to a view model.
/// </summary>
[TestClass]
public class UT_AvaloniaScriptEditorHosting
{
    /// <summary>
    /// Verifies that the editor supplies AvaloniaEdit's theme itself. Without it, TextEditor has
    /// no template and the control is blank. The sample app deliberately does not include it.
    /// </summary>
    [TestMethod]
    public Task Editor_HasTextView_WithoutHostIncludingAvaloniaEditTheme()
    {
        return HeadlessTestSession.RunAsync(() =>
        {
            using var editor = new AvaloniaScriptEditor();
            var window = Show(editor);

            editor.GetVisualDescendants().OfType<TextView>().Should().ContainSingle();

            window.Close();
            return Task.CompletedTask;
        });
    }

    /// <summary>
    /// Verifies that the theme is added to the app once, however many editors there are, so an app
    /// that already has it is left alone.
    /// </summary>
    [TestMethod]
    public Task CreatingMoreEditors_DoesNotAddTheThemeAgain()
    {
        return HeadlessTestSession.RunAsync(() =>
        {
            using var first = new AvaloniaScriptEditor();
            var themes = CountEditThemes();

            using var second = new AvaloniaScriptEditor();

            themes.Should().Be(1);
            CountEditThemes().Should().Be(1);
            return Task.CompletedTask;
        });

        static int CountEditThemes()
        {
            return Application.Current!.Styles
                .OfType<StyleInclude>()
                .Count(s => string.Equals(s.Source?.Host, "AvaloniaEdit", StringComparison.OrdinalIgnoreCase));
        }
    }

    /// <summary>
    /// Verifies that Script binds two-way by default, and that the value a view model echoes back
    /// while the user types does not move the caret.
    /// </summary>
    [TestMethod]
    public Task Script_BindsTwoWay_AndTypingKeepsTheCaret()
    {
        return HeadlessTestSession.RunAsync(() =>
        {
            var model = new Model { Text = "var x = 1;" };
            using var editor = new AvaloniaScriptEditor { DataContext = model };
            editor.Bind(AvaloniaScriptEditor.ScriptProperty, new Binding(nameof(Model.Text)));
            var window = Show(editor);
            editor.Script.Should().Be("var x = 1;");

            var textEditor = (TextEditor)editor.Content!;
            textEditor.TextArea.Focus();
            textEditor.CaretOffset = 4;
            window.KeyTextInput("a");
            window.KeyTextInput("b");

            model.Text.Should().Be("var abx = 1;");
            textEditor.CaretOffset.Should().Be(6);

            model.Text = "var y = 2;";
            editor.Script.Should().Be("var y = 2;");

            window.Close();
            return Task.CompletedTask;
        });
    }

    /// <summary>
    /// Verifies that a bound Environment starts analysis, and that a binding still live after the
    /// editor is disposed does not throw into the view model.
    /// </summary>
    [TestMethod]
    public Task Environment_Binds_AndLateUpdatesAfterDisposeAreIgnored()
    {
        return HeadlessTestSession.RunAsync(() =>
        {
            var model = new Model { Environment = ScriptEnvironment.Default };
            var editor = new AvaloniaScriptEditor { DataContext = model };
            editor.Bind(AvaloniaScriptEditor.EnvironmentProperty, new Binding(nameof(Model.Environment)));
            editor.Bind(AvaloniaScriptEditor.ScriptProperty, new Binding(nameof(Model.Text)));
            var window = Show(editor);

            editor.Environment.Should().BeSameAs(ScriptEnvironment.Default);
            editor.Manager.Should().NotBeNull();

            editor.Dispose();
            var update = () =>
            {
                model.Text = "late";
                model.Environment = null;
            };
            update.Should().NotThrow();

            window.Close();
            return Task.CompletedTask;
        });
    }

    /// <summary>
    /// Verifies that the call tip popup draws its signature. Popups do not inherit the editor's
    /// styles, so the tip would open but be empty if the theme were not app-wide.
    /// </summary>
    [TestMethod]
    public Task CallTip_DrawsItsSignature()
    {
        return HeadlessTestSession.RunAsync(async () =>
        {
            using var driver = new SampleWindowDriver();
            await driver.WaitForInitialAnalysisAsync();
            driver.SetScriptWithCaretAtEnd("Math.Sqrt");

            driver.Type("(");

            await driver.WaitUntilAsync(
                () => driver.Editor.ActiveCallTipWindow?.Child is { } child
                    && child.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Bounds.Width > 0),
                "the call tip to draw text");
        });
    }

    /// <summary>
    /// Verifies that a script run at any moment during start-up is the one on screen, not the
    /// empty document the editor began with.
    /// </summary>
    [TestMethod]
    [DataRow(0)]
    [DataRow(70)]
    [DataRow(250)]
    [DataRow(520)]
    public Task CompilingSoonAfterStartUp_CompilesTheScriptOnScreen(int delayMilliseconds)
    {
        return HeadlessTestSession.RunAsync(async () =>
        {
            using var editor = new AvaloniaScriptEditor
            {
                Environment = ScriptEnvironment.Default,
                Script = "6 * 7",
            };
            var window = Show(editor);
            await Task.Delay(delayMilliseconds);

            var script = await editor.CompileAsync();

            (await script.RunAsync<object?>()).Should().Be(42);
            window.Close();
        });
    }

    /// <summary>
    /// Verifies that the completion list appears in an app using Fluent2Theme, which is what the
    /// Avalonia app templates create.
    /// </summary>
    [TestMethod]
    public Task CompletionList_Appears_UnderFluent2Theme()
    {
        return HeadlessTestSession.RunAsync(async () =>
        {
            var styles = Application.Current!.Styles;
            var original = styles.OfType<FluentTheme>().Single();
            var index = styles.IndexOf(original);
            styles[index] = new Fluent2Theme();

            try
            {
                using var driver = new SampleWindowDriver();
                await driver.WaitForInitialAnalysisAsync();
                driver.SetScriptWithCaretAtEnd("Console");

                driver.Type(".Wri");

                await driver.WaitForSelectedCompletionAsync("Write");
            }
            finally
            {
                styles[index] = original;
            }
        });
    }

    private static Window Show(Control content)
    {
        var window = new Window { Width = 400, Height = 200, Content = content };
        window.Show();
        return window;
    }

    private sealed class Model : INotifyPropertyChanged
    {
        private string _text = string.Empty;
        private ScriptEnvironment? _environment;

        public event PropertyChangedEventHandler? PropertyChanged;

        public string Text
        {
            get => _text;
            set
            {
                _text = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Text)));
            }
        }

        public ScriptEnvironment? Environment
        {
            get => _environment;
            set
            {
                _environment = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Environment)));
            }
        }
    }
}
