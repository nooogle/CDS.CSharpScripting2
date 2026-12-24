namespace CDS.CSharpScript2.Avalonia.Sample;

/// <summary>
/// A script offered in the window's Examples list.
/// </summary>
/// <param name="Title">The name shown in the list.</param>
/// <param name="Code">The script itself.</param>
public record ExampleScript(string Title, string Code)
{
    /// <summary>The examples, in the order they are listed. The first is shown at start-up.</summary>
    public static IReadOnlyList<ExampleScript> All { get; } =
    [
        new("Hello, script",
            """
            // Press F5 (or the Run button) to run this script.
            var squares = Enumerable.Range(1, 5).Select(i => i * i).ToList();
            Console.WriteLine($"Squares: {string.Join(", ", squares)}");

            // The script's final expression is its result.
            squares.Sum()

            """),

        new("Use the app's data",
            """
            // Temperatures and Message belong to the app, not the script.
            // They are the public members of ScriptGlobals.cs.
            var average = Temperatures.Average();
            var warmDays = Temperatures.Count(t => t > average);

            Console.WriteLine($"Average: {average:0.0}");

            // The app reads this back when the script finishes.
            Message = $"{warmDays} days were warmer than average";

            """),

        new("Fix the errors",
            """
            // This script has two mistakes, underlined in red.
            // Hover over them, or open the Problems tab, to see what is wrong.
            var name = "world";
            int length = name;

            Console.WriteLine($"Hello, {nane}!");

            """),

        new("Tour the editor",
            """
            // COMPLETION: type a dot after "text" below, or press Ctrl+Space.
            // Press Enter or Tab to accept an entry.
            var text = "The quick brown fox";


            // CALL TIPS: type an opening bracket after Substring below.
            // Up and Down switch between overloads. Ctrl+Shift+Space brings the tip back.
            // text.Substring


            // HOVER: rest the mouse on Split to see what it does.
            var words = text.Split(' ');

            // DOCUMENTATION: click on Join, then press F1 (Fn+F1 on many Macs).
            // The panel then follows the caret. Click its links to explore.
            Console.WriteLine(string.Join(" / ", words));

            // THEMES: try View > Theme > Dark.

            """),
    ];
}
