using AwesomeAssertions;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Capturing;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.WindowsAPI;
using FlaUI.UIA3;

namespace UITests;

/// <summary>
/// Drives the Sample app's Basic demo out-of-process to verify the F1 docs panel: it stays hidden
/// until F1, then shows the page for the symbol at the caret beside the editor, or below it if the
/// window is narrow.
/// </summary>
[TestClass]
public class UT_BasicDemoDocsPanel
{
    private const string Script = "var shown = Math.Round(2.5, 0); var root = Math.Sqrt(4);";

    private static readonly System.Drawing.Size WideWindow = new(1000, 600);
    private static readonly System.Drawing.Size NarrowWindow = new(560, 600);

    [TestMethod]
    public void F1_WideWindow_ShowsDocsPanelBesideTheEditor()
    {
        StaThreadRunner.Run(() =>
        {
            using var app = BasicDemo.Launch();
            using var automation = new UIA3Automation();
            var window = app.GetMainWindow(automation, TimeSpan.FromSeconds(10));
            window.Should().NotBeNull("the Basic demo window should appear after launch");

            try
            {
                Resize(window!, WideWindow);
                FindPanel(window!).Should().BeNull("the docs panel is hidden until the user asks for it");

                PlaceCaretInRound(window!);
                Keyboard.Type(VirtualKeyShort.F1);

                var panel = WaitForPanel(window!);
                panel.Should().NotBeNull("F1 on a symbol should show the docs panel");

                var editor = window!.FindFirstDescendant(cf => cf.ByAutomationId("scintillaScriptEditor"))!;
                panel!.BoundingRectangle.Left.Should().BeGreaterThanOrEqualTo(
                    editor.BoundingRectangle.Right - 2,
                    "the panel sits in its own column to the right of the editor");

                var text = WaitForText(panel, "Math.Round");
                text.Should().Contain("Math.Round");
                text.Should().Contain("OVERLOADS");
            }
            finally
            {
                app.Close();
            }
        });
    }

    [TestMethod]
    public void F1_NarrowWindow_ShowsDocsPanelBelowTheEditor()
    {
        StaThreadRunner.Run(() =>
        {
            using var app = BasicDemo.Launch();
            using var automation = new UIA3Automation();
            var window = app.GetMainWindow(automation, TimeSpan.FromSeconds(10));
            window.Should().NotBeNull("the Basic demo window should appear after launch");

            try
            {
                Resize(window!, NarrowWindow);
                PlaceCaretInRound(window!);
                Keyboard.Type(VirtualKeyShort.F1);
                var panel = WaitForPanel(window!);
                panel.Should().NotBeNull("F1 on a symbol should show the docs panel");

                var editor = FindEditor(window!);
                var output = window!.FindFirstDescendant(cf => cf.ByAutomationId("outputPanel"))!;
                panel!.BoundingRectangle.Top.Should().BeGreaterThanOrEqualTo(editor.BoundingRectangle.Bottom);
                panel.BoundingRectangle.Bottom.Should().BeLessThanOrEqualTo(output.BoundingRectangle.Top);
                panel.BoundingRectangle.Left.Should().Be(editor.BoundingRectangle.Left);
                panel.BoundingRectangle.Width.Should().Be(editor.BoundingRectangle.Width);
            }
            finally
            {
                app.Close();
            }
        });
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void SplitterDragged_ResizesTheDocsPanel(bool isWide)
    {
        StaThreadRunner.Run(() =>
        {
            using var app = BasicDemo.Launch();
            using var automation = new UIA3Automation();
            var window = app.GetMainWindow(automation, TimeSpan.FromSeconds(10));
            window.Should().NotBeNull("the Basic demo window should appear after launch");

            try
            {
                Resize(window!, isWide ? WideWindow : NarrowWindow);
                PlaceCaretInRound(window!);
                Keyboard.Type(VirtualKeyShort.F1);
                var panel = WaitForPanel(window!);
                panel.Should().NotBeNull("F1 on a symbol should show the docs panel");

                var before = panel!.BoundingRectangle;
                var editor = FindEditor(window!).BoundingRectangle;
                var start = isWide
                    ? new System.Drawing.Point((editor.Right + before.Left) / 2, (editor.Top + editor.Bottom) / 2)
                    : new System.Drawing.Point((editor.Left + editor.Right) / 2, (editor.Bottom + before.Top) / 2);
                var end = new System.Drawing.Point(start.X - (isWide ? 40 : 0), start.Y - (isWide ? 0 : 30));
                Mouse.Drag(start, end, MouseButton.Left);

                WaitUntil(() => Grew()).Should().BeTrue("dragging the splitter towards the editor gives the docs more room");

                bool Grew()
                {
                    var now = panel.BoundingRectangle;
                    return isWide ? now.Width >= before.Width + 30 : now.Height >= before.Height + 20;
                }
            }
            finally
            {
                app.Close();
            }
        });
    }

    [TestMethod]
    public void WindowResized_WhileDocsAreOpen_MovesTheDocs()
    {
        RunWithDocsOpen(isWide: true, (window, panel) =>
        {
            IsBeside().Should().BeTrue("the window starts wide");

            Resize(window, NarrowWindow);
            WaitUntil(IsBelow).Should().BeTrue("there is no longer room for the docs beside the editor");

            Resize(window, WideWindow);
            WaitUntil(IsBeside).Should().BeTrue("there is room for the docs beside the editor again");

            bool IsBeside()
            {
                var docs = panel.BoundingRectangle;
                var editor = FindEditor(window).BoundingRectangle;
                return docs.Left >= editor.Right && docs.Top == editor.Top;
            }

            bool IsBelow()
            {
                var docs = panel.BoundingRectangle;
                var editor = FindEditor(window).BoundingRectangle;
                return docs.Top >= editor.Bottom && docs.Left == editor.Left && docs.Width == editor.Width;
            }
        });
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void DocsClosed_GivesTheirSpaceBackToTheEditor(bool isWide)
    {
        RunWithDocsOpen(isWide, (window, panel) =>
        {
            var whileOpen = FindEditor(window).BoundingRectangle;

            CloseDocs(window, panel);

            var output = window.FindFirstDescendant(cf => cf.ByAutomationId("outputPanel"))!;
            WaitUntil(() => HasGrown()).Should().BeTrue("the editor takes the space the docs had");
            FindEditor(window).BoundingRectangle.Width.Should().Be(output.BoundingRectangle.Width);

            bool HasGrown()
            {
                var now = FindEditor(window).BoundingRectangle;
                return isWide
                    ? now.Width >= whileOpen.Width + 200 * ScaleOf(window)
                    : now.Height >= whileOpen.Height * 1.8;
            }
        });
    }

    [TestMethod]
    public void SplitterDraggedToEitherEnd_WideWindow_KeepsBothSidesReadable()
    {
        RunWithDocsOpen(isWide: true, (window, panel) =>
        {
            var editor = FindEditor(window);
            var scale = ScaleOf(window);
            var docsRight = panel.BoundingRectangle.Right;

            // The limits are 300 for the script and 200 for the docs, less their margins and the splitter.
            DragSplitter(window, panel, start => start with { X = editor.BoundingRectangle.Left + 5 });
            WaitUntil(() => editor.BoundingRectangle.Width <= 300 * scale).Should().BeTrue("the docs can take most of the width");
            editor.BoundingRectangle.Width.Should().BeGreaterThan((int)(260 * scale));

            DragSplitter(window, panel, start => start with { X = docsRight - 5 });
            WaitUntil(() => panel.BoundingRectangle.Width <= 200 * scale).Should().BeTrue("the editor can take most of the width");
            panel.BoundingRectangle.Width.Should().BeGreaterThan((int)(170 * scale));
        });
    }

    [TestMethod]
    public void SplitterDraggedToEitherEnd_NarrowWindow_KeepsBothSidesReadable()
    {
        RunWithDocsOpen(isWide: false, (window, panel) =>
        {
            var editor = FindEditor(window);
            var docsBottom = panel.BoundingRectangle.Bottom;

            // The docs are limited to between 20% and 80% of the height, which includes the margins.
            DragSplitter(window, panel, start => start with { Y = editor.BoundingRectangle.Top + 5 });
            WaitUntil(() => DocsShare() > 0.7).Should().BeTrue("the docs can take most of the height");
            DocsShare().Should().BeLessThan(0.9);

            DragSplitter(window, panel, start => start with { Y = docsBottom - 5 });
            WaitUntil(() => DocsShare() < 0.3).Should().BeTrue("the editor can take most of the height");
            DocsShare().Should().BeGreaterThan(0.1);

            double DocsShare()
            {
                double docs = panel.BoundingRectangle.Height;
                return docs / (docs + editor.BoundingRectangle.Height);
            }
        });
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void DocsReopened_AfterSplitterDragged_KeepTheirSize(bool isWide)
    {
        RunWithDocsOpen(isWide, (window, panel) =>
        {
            var original = panel.BoundingRectangle.Size;
            DragSplitter(window, panel, start => isWide ? start with { X = start.X - 40 } : start with { Y = start.Y - 30 });
            WaitUntil(() => panel.BoundingRectangle.Size != original).Should().BeTrue("the splitter resizes the docs");
            Thread.Sleep(300);
            var dragged = panel.BoundingRectangle;

            CloseDocs(window, panel);

            // Closing the docs gives the editor the focus back.
            Keyboard.Type(VirtualKeyShort.F1);
            var reopened = WaitForPanel(window);

            reopened.Should().NotBeNull("F1 should bring the docs back");
            WaitUntil(() => reopened!.BoundingRectangle == dragged);
            reopened!.BoundingRectangle.Should().Be(dragged);
        });
    }

    [TestMethod]
    public void Escape_InDocsPanel_HidesThePanel()
    {
        StaThreadRunner.Run(() =>
        {
            using var app = BasicDemo.Launch();
            using var automation = new UIA3Automation();
            var window = app.GetMainWindow(automation, TimeSpan.FromSeconds(10));
            window.Should().NotBeNull("the Basic demo window should appear after launch");

            try
            {
                PlaceCaretInRound(window!);
                Keyboard.Type(VirtualKeyShort.F1);
                var panel = WaitForPanel(window!);
                panel.Should().NotBeNull("F1 on a symbol should show the docs panel");

                // Focus moves into the panel with a click on its body, as a user reading it would.
                panel!.FindFirstDescendant(cf => cf.ByControlType(FlaUI.Core.Definitions.ControlType.Document))?.Click();
                Keyboard.Type(VirtualKeyShort.ESCAPE);

                WaitUntil(() => FindPanel(window!) is null).Should().BeTrue("Escape in the panel should close it");
            }
            finally
            {
                app.Close();
            }
        });
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void NamedLinks_CanBeFollowedWithTheKeyboardOrAutomation(bool invokeThroughAutomation)
    {
        StaThreadRunner.Run(() =>
        {
            using var app = BasicDemo.Launch();
            using var automation = new UIA3Automation();
            var window = app.GetMainWindow(automation, TimeSpan.FromSeconds(10));
            window.Should().NotBeNull();

            try
            {
                PlaceCaretInRound(window!);
                Keyboard.Type(VirtualKeyShort.F1);
                var panel = WaitForPanel(window!);
                panel.Should().NotBeNull();
                WaitForText(panel!, "Math.Round").Should().Contain("OVERLOADS");

                var document = panel!.FindFirstDescendant(cf => cf.ByControlType(ControlType.Document))!;
                var links = document.FindAllDescendants(cf => cf.ByControlType(ControlType.Hyperlink));
                links.Length.Should().BeGreaterThan(1);
                links[0].Name.Should().Be("Math");
                links[1].Name.Should().NotBeNullOrEmpty();

                if (invokeThroughAutomation)
                {
                    links[0].Patterns.Invoke.Pattern.Invoke();
                }
                else
                {
                    window!.SetForeground();
                    document.Focus();
                    Keyboard.Type(VirtualKeyShort.TAB);
                    WaitUntil(() => SelectedText() == "Math").Should().BeTrue();
                    Keyboard.Type(VirtualKeyShort.TAB);
                    WaitUntil(() => SelectedText() == links[1].Name).Should().BeTrue();
                    Keyboard.Press(VirtualKeyShort.SHIFT);
                    try
                    {
                        Keyboard.Type(VirtualKeyShort.TAB);
                    }
                    finally
                    {
                        Keyboard.Release(VirtualKeyShort.SHIFT);
                    }

                    WaitUntil(() => SelectedText() == "Math").Should().BeTrue();
                    Keyboard.Type(VirtualKeyShort.RETURN);
                }

                WaitForText(panel, "Provides constants and static methods").Should().Contain("METHODS");
                panel.FindFirstDescendant(cf => cf.ByName("Browsing")).Should().NotBeNull();

                string? SelectedText() => document.Patterns.Text.Pattern.GetSelection().FirstOrDefault()?.GetText(-1);
            }
            finally
            {
                app.Close();
            }
        });
    }

    [TestMethod]
    public void ClickingALink_ShowsTheLinkedPageAndSwitchesToBrowsing()
    {
        StaThreadRunner.Run(() =>
        {
            using var app = BasicDemo.Launch();
            using var automation = new UIA3Automation();
            var window = app.GetMainWindow(automation, TimeSpan.FromSeconds(10));
            window.Should().NotBeNull("the Basic demo window should appear after launch");

            try
            {
                PlaceCaretInRound(window!);
                Keyboard.Type(VirtualKeyShort.F1);
                var panel = WaitForPanel(window!);
                panel.Should().NotBeNull("F1 on a symbol should show the docs panel");
                WaitForText(panel!, "Math.Round");

                // "Math" in the kind line ("Method · Math") links to the type's page.
                window!.SetForeground();
                ClickLink(panel!, "Math");

                WaitForText(panel, "Provides constants and static methods").Should().Contain("METHODS");
                panel.FindFirstDescendant(cf => cf.ByName("Browsing")).Should().NotBeNull("following a link enters browsing mode");
            }
            finally
            {
                app.Close();
            }
        });
    }

    [TestMethod]
    public void MovingTheCaret_WhileFollowing_UpdatesThePage()
    {
        StaThreadRunner.Run(() =>
        {
            using var app = BasicDemo.Launch();
            using var automation = new UIA3Automation();
            var window = app.GetMainWindow(automation, TimeSpan.FromSeconds(10));
            window.Should().NotBeNull("the Basic demo window should appear after launch");

            try
            {
                PlaceCaretInRound(window!);
                Keyboard.Type(VirtualKeyShort.F1);
                var panel = WaitForPanel(window!);
                panel.Should().NotBeNull("F1 on a symbol should show the docs panel");
                WaitForText(panel!, "Math.Round");

                // Move the caret into "Sqrt" on the second statement; the panel follows after a short pause.
                BasicDemo.PressCtrlKey(VirtualKeyShort.END);
                for (var i = 0; i < 6; i++)
                {
                    Keyboard.Type(VirtualKeyShort.LEFT);
                }

                WaitForText(panel, "Math.Sqrt").Should().Contain("Math.Sqrt");
            }
            finally
            {
                app.Close();
            }
        });
    }

    [TestMethod]
    public void BackButton_AfterFollowingALink_ReturnsToThePreviousPage()
    {
        StaThreadRunner.Run(() =>
        {
            using var app = BasicDemo.Launch();
            using var automation = new UIA3Automation();
            var window = app.GetMainWindow(automation, TimeSpan.FromSeconds(10));
            window.Should().NotBeNull("the Basic demo window should appear after launch");

            try
            {
                PlaceCaretInRound(window!);
                Keyboard.Type(VirtualKeyShort.F1);
                var panel = WaitForPanel(window!);
                panel.Should().NotBeNull("F1 on a symbol should show the docs panel");
                WaitForText(panel!, "Math.Round");

                window!.SetForeground();
                ClickLink(panel!, "Math");
                WaitForText(panel, "Provides constants and static methods");

                window!.SetForeground();
                panel.FindFirstDescendant(cf => cf.ByName("◀"))!.AsButton().Click();
                WaitForText(panel, "Math.Round").Should().Contain("OVERLOADS");
            }
            finally
            {
                app.Close();
            }
        });
    }

    [TestMethod]
    public void CloseButton_HidesThePanel_AndF1BringsItBackFresh()
    {
        StaThreadRunner.Run(() =>
        {
            using var app = BasicDemo.Launch();
            using var automation = new UIA3Automation();
            var window = app.GetMainWindow(automation, TimeSpan.FromSeconds(10));
            window.Should().NotBeNull("the Basic demo window should appear after launch");

            try
            {
                PlaceCaretInRound(window!);
                Keyboard.Type(VirtualKeyShort.F1);
                var panel = WaitForPanel(window!);
                panel.Should().NotBeNull("F1 on a symbol should show the docs panel");
                WaitForText(panel!, "Math.Round");

                window!.SetForeground();
                panel!.FindFirstDescendant(cf => cf.ByName("✕"))!.AsButton().Click();
                WaitUntil(() => FindPanel(window!) is null).Should().BeTrue("the close button should hide the panel");

                window.SetForeground();

                // The editor has focus again, so F1 reopens the panel on the symbol at the caret.
                Keyboard.Type(VirtualKeyShort.F1);
                panel = WaitForPanel(window!);
                panel.Should().NotBeNull("F1 should bring the panel back");
                WaitForText(panel!, "Math.Round");
                panel!.FindFirstDescendant(cf => cf.ByName("◀"))!.AsButton().IsEnabled.Should().BeFalse("history starts fresh");
            }
            finally
            {
                app.Close();
            }
        });
    }

    [TestMethod]
    public void ThemeRadioButtons_Dark_RecolorsTheDocsPanel()
    {
        StaThreadRunner.Run(() =>
        {
            using var app = BasicDemo.Launch();
            using var automation = new UIA3Automation();
            var window = app.GetMainWindow(automation, TimeSpan.FromSeconds(10));
            window.Should().NotBeNull("the Basic demo window should appear after launch");

            try
            {
                window!.FindFirstDescendant(cf => cf.ByAutomationId("rbThemeLight"))!.AsRadioButton().Click();
                PlaceCaretInRound(window);
                Keyboard.Type(VirtualKeyShort.F1);
                var panel = WaitForPanel(window);
                panel.Should().NotBeNull("F1 on a symbol should show the docs panel");
                WaitForText(panel!, "Math.Round");
                BrightnessOf(panel!).Should().BeGreaterThan(0.6f, "the light theme has a light panel");

                window.FindFirstDescendant(cf => cf.ByAutomationId("rbThemeDark"))!.AsRadioButton().Click();
                WaitUntil(() => BrightnessOf(panel!) < 0.4f).Should().BeTrue("the dark theme has a dark panel");
            }
            finally
            {
                app.Close();
            }
        });
    }

    private static void RunWithDocsOpen(bool isWide, Action<Window, AutomationElement> test)
    {
        StaThreadRunner.Run(() =>
        {
            using var app = BasicDemo.Launch();
            using var automation = new UIA3Automation();
            var window = app.GetMainWindow(automation, TimeSpan.FromSeconds(10));
            window.Should().NotBeNull("the Basic demo window should appear after launch");

            try
            {
                Resize(window!, isWide ? WideWindow : NarrowWindow);
                PlaceCaretInRound(window!);
                Keyboard.Type(VirtualKeyShort.F1);
                var panel = WaitForPanel(window!);
                panel.Should().NotBeNull("F1 on a symbol should show the docs panel");

                test(window!, panel!);
            }
            finally
            {
                app.Close();
            }
        });
    }

    private static void CloseDocs(Window window, AutomationElement panel)
    {
        window.SetForeground();
        panel.FindFirstDescendant(cf => cf.ByName("✕"))!.AsButton().Click();
        WaitUntil(() => FindPanel(window) is null).Should().BeTrue("the close button should hide the docs");
    }

    private static void DragSplitter(
        Window window,
        AutomationElement panel,
        Func<System.Drawing.Point, System.Drawing.Point> getEnd)
    {
        var docs = panel.BoundingRectangle;
        var editor = FindEditor(window).BoundingRectangle;
        var isBeside = docs.Left >= editor.Right;
        var start = isBeside
            ? new System.Drawing.Point((editor.Right + docs.Left) / 2, (editor.Top + editor.Bottom) / 2)
            : new System.Drawing.Point((editor.Left + editor.Right) / 2, (editor.Bottom + docs.Top) / 2);

        window.SetForeground();
        Mouse.Drag(start, getEnd(start), MouseButton.Left);
    }

    /// <summary>The panel's average brightness; text is sparse enough that the background dominates.</summary>
    private static float BrightnessOf(AutomationElement element)
    {
        using var capture = Capture.Element(element);
        using var bitmap = new System.Drawing.Bitmap(capture.Bitmap);

        float total = 0;
        var samples = 0;
        for (var y = 0; y < bitmap.Height; y += 4)
        {
            for (var x = 0; x < bitmap.Width; x += 4)
            {
                total += bitmap.GetPixel(x, y).GetBrightness();
                samples++;
            }
        }

        return total / samples;
    }

    private static void ClickLink(AutomationElement panel, string text)
    {
        var document = panel.FindFirstDescendant(cf => cf.ByControlType(ControlType.Document))!;
        var range = document.Patterns.Text.Pattern.DocumentRange.FindText(text, false, false);
        range.Should().NotBeNull();
        var rectangle = range.GetBoundingRectangles().First();
        Mouse.Click(new System.Drawing.Point(
            (int)(rectangle.Left + rectangle.Width / 2),
            (int)(rectangle.Top + rectangle.Height / 2)));
    }

    private static AutomationElement FindEditor(Window window) =>
        window.FindFirstDescendant(cf => cf.ByAutomationId("scintillaScriptEditor"))!;

    // The docs' place depends on the width in logical pixels, so the size here is too.
    private static void Resize(Window window, System.Drawing.Size logicalSize)
    {
        var scale = ScaleOf(window);
        window.Patterns.Transform.Pattern.Resize(logicalSize.Width * scale, logicalSize.Height * scale);
        Thread.Sleep(300);
    }

    private static double ScaleOf(Window window) =>
        GetDpiForWindow(window.Properties.NativeWindowHandle.Value) / 96.0;

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr window);

    private static void PlaceCaretInRound(Window window)
    {
        // Mouse and keyboard input is global, so make sure the app (not another window) receives it.
        window.SetForeground();
        BasicDemo.FocusEditor(window).Should().NotBeNull();
        BasicDemo.SelectAllAndDelete();

        System.Windows.Forms.Clipboard.SetText(Script);
        BasicDemo.PressCtrlKey(VirtualKeyShort.KEY_V);
        Thread.Sleep(300);

        // Back from the end of the line into the middle of "Round".
        BasicDemo.PressCtrlKey(VirtualKeyShort.HOME);
        for (var i = 0; i < Script.IndexOf("Round") + 2; i++)
        {
            Keyboard.Type(VirtualKeyShort.RIGHT);
        }
    }

    private static AutomationElement? FindPanel(Window window)
    {
        var panel = window.FindFirstDescendant(cf => cf.ByAutomationId("docsPanel"));
        return panel is { IsOffscreen: false } ? panel : null;
    }

    private static AutomationElement? WaitForPanel(Window window)
    {
        AutomationElement? panel = null;
        WaitUntil(() => (panel = FindPanel(window)) is not null);
        return panel;
    }

    private static string WaitForText(AutomationElement panel, string expected)
    {
        var text = string.Empty;
        WaitUntil(() =>
        {
            var document = panel.FindFirstDescendant(cf => cf.ByControlType(FlaUI.Core.Definitions.ControlType.Document));
            text = document?.Patterns.Text.PatternOrDefault?.DocumentRange.GetText(-1) ?? string.Empty;
            return text.Contains(expected);
        });
        return text;
    }

    private static bool WaitUntil(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(8);
        while (DateTime.UtcNow < deadline)
        {
            if (condition())
            {
                return true;
            }

            Thread.Sleep(150);
        }

        return condition();
    }
}
