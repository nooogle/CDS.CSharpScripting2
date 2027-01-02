# CDS.CSharpScript2.AvaloniaEditor

A C# script editor control for [Avalonia](https://avaloniaui.net) apps on Windows, macOS and Linux.
Your users write C# scripts with completion and live error checking, and your app compiles and runs them.

![The sample app, showing the editor, output and documentation panel](https://raw.githubusercontent.com/nooogle/CDS.CSharpScripting2/master/docs/images/avalonia-dark.png)

- **Code completion** with a description of each entry
- **Call tips** showing parameters and overloads
- **Hover info** for symbols and errors
- **Live errors and warnings**, underlined as you type
- **Syntax highlighting** that follows your app's light or dark theme
- **Word wrap**, which you can turn off
- **Documentation panel** showing the full docs for whatever is at the caret (F1)

![Code completion showing an entry's description](https://raw.githubusercontent.com/nooogle/CDS.CSharpScripting2/master/docs/images/avalonia-completion.png)

> **Scripts are not sandboxed.** A script can do anything your app can, including reading files and
> using the network. Only run scripts you trust.

## Quick start

You need an Avalonia 12 app on .NET 10 or later. To create one:

```shell
dotnet new install Avalonia.Templates
dotnet new avalonia.app -o MyApp
cd MyApp
```

**1. Install the package**

```shell
dotnet add package CDS.CSharpScript2.AvaloniaEditor
```

**2. Add the editor to your window** (`MainWindow.axaml`)

```xml
<Window xmlns="https://github.com/avaloniaui"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        xmlns:editor="using:CDS.CSharpScript2.AvaloniaEditor"
        x:Class="MyApp.MainWindow"
        Title="My scripts" Width="800" Height="500">
  <DockPanel>
    <Button DockPanel.Dock="Top" Content="Run" Click="OnRunClick" />
    <TextBlock DockPanel.Dock="Bottom" x:Name="ResultText" Margin="8" />
    <editor:AvaloniaScriptEditor x:Name="ScriptEditor" />
  </DockPanel>
</Window>
```

**3. Switch it on, and run the script** (`MainWindow.axaml.cs`)

```csharp
using System;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using CDS.CSharpScript2;

namespace MyApp;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();

        // Setting Environment starts completion and error checking.
        ScriptEditor.Environment = ScriptEnvironment.Default;
        ScriptEditor.Script = "var x = 6;\nx * 7";

        // The editor holds compiler resources, so release them with the window.
        Closed += (_, _) => ScriptEditor.Dispose();
    }

    private async void OnRunClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            var script = await ScriptEditor.CompileAsync();

            if (script.HasErrors)
            {
                ResultText.Text = string.Join("\n", script.CompilationOutput.Messages);
                return;
            }

            // The value of a script's last expression is its result.
            // Task.Run keeps the window responsive while the script runs.
            var result = await Task.Run(() => script.RunAsync<object?>());
            ResultText.Text = $"Result: {result}";
        }
        catch (Exception ex)
        {
            ResultText.Text = $"The script failed: {ex.Message}";
        }
    }
}
```

`dotnet run`, then click **Run** to see `Result: 42`.

## Choosing what scripts can use

`ScriptEnvironment.Default` gives scripts the `System` namespace and `Console`, and little else. Add
what your scripts need. Each `With…` call returns a new environment:

```csharp
using System.Linq;

ScriptEditor.Environment = ScriptEnvironment.Default
    .WithAdditionalNamespaceName("System.Linq")               // like a using directive
    .WithAdditionalReferenceForType(typeof(Enumerable));      // the assembly it lives in
```

If a type you expect is underlined as unknown, a missing namespace or reference is the usual reason.

## Sharing your app's objects with scripts

Put what scripts may use in a public class. Its public members are available in the script by name:

```csharp
public class ScriptGlobals
{
    public double[] Temperatures { get; } = [18.5, 21.0, 19.5];
    public string? Message { get; set; }
}
```

Tell the editor about the type, then pass an object when you run the script:

```csharp
ScriptEditor.Environment = ScriptEnvironment.Default.WithGlobalType<ScriptGlobals>();
ScriptEditor.Script = "Message = $\"First reading: {Temperatures[0]}\";";

var globals = new ScriptGlobals();
var script = await ScriptEditor.CompileAsync();
await script.RunAsync(globals);

// globals.Message is now "First reading: 18.5"
```

If you run the script with `Task.Run`, its calls into your objects arrive on a background thread. Use
`Dispatcher.UIThread.Post` in any member that touches the UI.

## Showing console output

`ScriptConsoleRedirect` sends everything the script writes to `Console` to your own handler:

```csharp
using System.Text;
using CDS.CSharpScript2.Output;

var output = new StringBuilder();

using (new ScriptConsoleRedirect(text => { lock (output) output.Append(text); }))
{
    await Task.Run(() => script.RunAsync());
}

OutputBox.Text = output.ToString();
```

To show output while the script is still running, copy `ScriptRunner.cs` from the
[sample](https://github.com/nooogle/CDS.CSharpScripting2/tree/master/CDS.CSharpScript2.Avalonia.Sample).
It updates the window in batches, because updating on every write freezes it when a script prints a lot.

`ScriptConsoleRedirect` redirects `Console` for the whole app until it is disposed, so run one script at a time.

## Using MVVM

`Script` and `Environment` can be bound. `Script` is two-way, so the view model follows the user's typing.

The view model, here using [CommunityToolkit.Mvvm](https://www.nuget.org/packages/CommunityToolkit.Mvvm):

```csharp
public partial class MainViewModel : ObservableObject
{
    [ObservableProperty]
    private string _scriptText = "1 + 1";

    public ScriptEnvironment ScriptEnvironment { get; } = ScriptEnvironment.Default;
}
```

The window, with its `DataContext` set to a `MainViewModel`:

```xml
<Window ...
        xmlns:vm="using:MyApp"
        x:DataType="vm:MainViewModel">
  <editor:AvaloniaScriptEditor Script="{Binding ScriptText}"
                               Environment="{Binding ScriptEnvironment}" />
</Window>
```

## Documentation panel (F1)

`DocsPanel` shows the documentation for the symbol at the caret, and follows the caret as it moves.
Put it wherever suits your layout:

```xml
<Grid ColumnDefinitions="*,Auto">
  <editor:AvaloniaScriptEditor x:Name="ScriptEditor" />
  <editor:DocsPanel x:Name="DocsPanel" Grid.Column="1" Width="340" IsVisible="False" />
</Grid>
```

It never shows or hides itself, so connect it to the editor and respond to its two events:

```csharp
DocsPanel.Editor = ScriptEditor;
DocsPanel.ShowRequested += (_, _) => DocsPanel.IsVisible = true;     // F1 in the editor
DocsPanel.CloseRequested += (_, _) => DocsPanel.IsVisible = false;   // its close button, or Escape while using it
```

If you hide it some other way, such as closing a tab, call `DocsPanel.Close()` so the next F1 starts fresh.

## Keyboard shortcuts

| Keys | Action |
|------|--------|
| Ctrl+Space | Show completion |
| Enter, Tab | Accept the highlighted entry |
| Ctrl+Shift+Space | Show the call tip |
| Up, Down | Switch between overloads in a call tip |
| F1 | Show documentation for the symbol at the caret |
| Tab, Shift+Tab | Move between links in the documentation panel |
| Enter | Follow the focused documentation link |

On a Mac, use Control rather than Command. F1 may need the Fn key, and macOS may already use
Ctrl+Space to switch input sources (System Settings > Keyboard > Keyboard Shortcuts).

## Main members of `AvaloniaScriptEditor`

| Member | Description |
|--------|-------------|
| `Environment` | What scripts can use. Nothing is analysed until this is set. |
| `Script` | The script text. |
| `CompileAsync()` | Compiles the script. Check `HasErrors` on the result, then call its `RunAsync`. |
| `DiagnosticsUpdated` | Raised after the user pauses typing, with the current errors and warnings. |
| `HasErrors`, `CurrentDiagnostics` | The same results, to read at any time. |
| `ColorTheme` | Set to `EditorTheme.Light` or `EditorTheme.Dark` to stop following the app's theme. |
| `WordWrap` | Whether long lines wrap. `True` by default; set it to `False` to scroll sideways instead. |
| `Dispose()` | Releases compiler resources. Call it when the window closes. |

## Sample app

The [Avalonia sample](https://github.com/nooogle/CDS.CSharpScripting2/tree/master/CDS.CSharpScript2.Avalonia.Sample)
has all of this working in one window. `ScriptRunner.cs` in the sample is written to be copied into your own app.

## Theming

The editor is built on [AvaloniaEdit](https://github.com/AvaloniaUI/AvaloniaEdit) and adds AvaloniaEdit's
Fluent theme to your app if you have not included one. That suits both `FluentTheme` and `Fluent2Theme`. If your app uses Avalonia's Simple theme, include
AvaloniaEdit's matching one in `App.axaml`:

```xml
<StyleInclude Source="avares://AvaloniaEdit/Themes/Simple/AvaloniaEdit.xaml" />
```

## Requirements

- .NET 10 or later
- Avalonia 12.2.2 or later

## Attributions

Icon by [Flaticon Uicons](https://www.flaticon.com/uicons)
