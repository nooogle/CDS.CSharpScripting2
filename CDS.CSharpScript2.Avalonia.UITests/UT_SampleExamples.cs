using Avalonia.Controls;
using Avalonia.Input;
using AwesomeAssertions;
using CDS.CSharpScript2.Avalonia.Sample;

namespace CDS.CSharpScript2.Avalonia.UITests;

/// <summary>
/// Checks that every example the sample app offers behaves as its comments say.
/// </summary>
[TestClass]
public class UT_SampleExamples
{
    /// <summary>
    /// Verifies the number of errors each example starts with: none, except the one about errors.
    /// </summary>
    [TestMethod]
    [DataRow("Hello, script", 0)]
    [DataRow("Use the app's data", 0)]
    [DataRow("Fix the errors", 2)]
    [DataRow("Tour the editor", 0)]
    public Task Example_HasExpectedErrorCount(string title, int expectedErrors)
    {
        return HeadlessTestSession.RunAsync(async () =>
        {
            using var driver = new SampleWindowDriver();
            await driver.WaitForInitialAnalysisAsync();

            await SelectAsync(driver, title);

            driver.Editor.CurrentDiagnostics
                .Count(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error)
                .Should().Be(expectedErrors);
        });
    }

    /// <summary>
    /// Verifies that a script can read the app's globals and hand a value back.
    /// </summary>
    [TestMethod]
    public Task GlobalsExample_ReadsAppData_AndReturnsMessage()
    {
        return HeadlessTestSession.RunAsync(async () =>
        {
            using var driver = new SampleWindowDriver();
            await driver.WaitForInitialAnalysisAsync();
            await SelectAsync(driver, "Use the app's data");

            driver.TextEditor.TextArea.Focus();
            driver.PressKey(Key.F5, PhysicalKey.F5);

            await driver.WaitUntilAsync(() => driver.Output.Text?.Contains("Finished.") == true, "the run to finish");

            driver.Output.Text.Should()
                .Contain("Average: 21.0")
                .And.Contain("Message from the script: 2 days were warmer than average");
        });
    }

    /// <summary>
    /// Verifies that an exception thrown by a script is reported and leaves the app able to run again.
    /// </summary>
    [TestMethod]
    public Task ScriptThatThrows_ReportsError_AndRunIsEnabledAgain()
    {
        return HeadlessTestSession.RunAsync(async () =>
        {
            using var driver = new SampleWindowDriver();
            await driver.WaitForInitialAnalysisAsync();
            var runButton = driver.Window.FindControl<Button>("RunButton")!;

            driver.Editor.Script = "throw new Exception(\"boom\");";
            driver.TextEditor.TextArea.Focus();
            driver.PressKey(Key.F5, PhysicalKey.F5);

            await driver.WaitUntilAsync(() => driver.Output.Text?.Contains("Error: boom") == true, "the error");
            await driver.WaitUntilAsync(() => runButton.IsEnabled, "Run to be enabled again");

            driver.Output.Text.Should().NotContain("Finished.");
        });
    }

    /// <summary>
    /// Verifies that a script printing thousands of lines does not freeze the window, and that
    /// its last line is shown.
    /// </summary>
    [TestMethod]
    public Task ScriptThatPrintsALot_KeepsTheWindowResponsive()
    {
        return HeadlessTestSession.RunAsync(async () =>
        {
            using var driver = new SampleWindowDriver();
            await driver.WaitForInitialAnalysisAsync();
            driver.Editor.Script = "for (var i = 1; i <= 5000; i++) Console.WriteLine($\"line {i}\");";
            driver.TextEditor.TextArea.Focus();

            var longest = TimeSpan.Zero;
            var last = System.Diagnostics.Stopwatch.StartNew();
            var heartbeat = new global::Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) };
            heartbeat.Tick += (_, _) =>
            {
                longest = last.Elapsed > longest ? last.Elapsed : longest;
                last.Restart();
            };
            heartbeat.Start();
            driver.PressKey(Key.F5, PhysicalKey.F5);

            await driver.WaitUntilAsync(() => driver.Output.Text?.Contains("Finished.") == true, "the run to finish");
            heartbeat.Stop();

            driver.Output.Text.Should().Contain("line 5000");
            Console.WriteLine($"Longest pause: {longest.TotalMilliseconds:0} ms");
            longest.Should().BeLessThan(TimeSpan.FromSeconds(3));
        });
    }

    private static async Task SelectAsync(SampleWindowDriver driver, string title)
    {
        var example = ExampleScript.All.Single(e => e.Title == title);
        var box = driver.Window.FindControl<ComboBox>("ExamplesBox")!;
        if (ReferenceEquals(box.SelectedItem, example))
        {
            return;
        }

        var analysed = false;
        driver.Editor.DiagnosticsUpdated += (_, _) => analysed = true;
        box.SelectedItem = example;

        await driver.WaitUntilAsync(() => analysed, "the example to be analysed");
        driver.Editor.Script.Should().Be(example.Code);
    }
}
