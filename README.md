# CDS.CSharpScripting2

[![CI](https://github.com/nooogle/CDS.CSharpScripting2/actions/workflows/ci.yml/badge.svg)](https://github.com/nooogle/CDS.CSharpScripting2/actions/workflows/ci.yml)
[![CodeQL](https://github.com/nooogle/CDS.CSharpScripting2/actions/workflows/codeql.yml/badge.svg)](https://github.com/nooogle/CDS.CSharpScripting2/actions/workflows/codeql.yml)
[![OpenSSF Scorecard](https://api.securityscorecards.dev/projects/github.com/nooogle/CDS.CSharpScripting2/badge)](https://securityscorecards.dev/viewer/?uri=github.com/nooogle/CDS.CSharpScripting2)
[![NuGet: CDS.CSharpScript2](https://img.shields.io/nuget/v/CDS.CSharpScript2?label=CDS.CSharpScript2)](https://www.nuget.org/packages/CDS.CSharpScript2)
[![NuGet: CDS.CSharpScript2.ScintillaEditor](https://img.shields.io/nuget/v/CDS.CSharpScript2.ScintillaEditor?label=CDS.CSharpScript2.ScintillaEditor)](https://www.nuget.org/packages/CDS.CSharpScript2.ScintillaEditor)
[![NuGet: CDS.CSharpScript2.AvaloniaEditor](https://img.shields.io/nuget/v/CDS.CSharpScript2.AvaloniaEditor?label=CDS.CSharpScript2.AvaloniaEditor)](https://www.nuget.org/packages/CDS.CSharpScript2.AvaloniaEditor)
[![License](https://img.shields.io/github/license/nooogle/CDS.CSharpScripting2)](LICENSE)

A Roslyn-powered C# scripting framework for .NET. Embed a full C# script engine — with compilation, execution, code completion, syntax highlighting, and signature help — into any .NET application.

![The Avalonia sample app, showing the script editor, output and documentation panel](docs/images/avalonia-dark.png)

## Which package do I need?

| I want to… | Install | Runs on |
|------------|---------|---------|
| Run C# scripts from my code, with no editor | `CDS.CSharpScript2` | .NET 10, .NET Framework 4.8 |
| Put a script editor in an **Avalonia** app | `CDS.CSharpScript2.AvaloniaEditor` | .NET 10 on Windows, macOS and Linux |
| Put a script editor in a **WinForms** app | `CDS.CSharpScript2.ScintillaEditor` | .NET 10 and .NET Framework 4.8, on Windows |

The editor packages include the core engine, so you only need to install one.

## Try it

With the [.NET 10 SDK](https://dotnet.microsoft.com/download) or later, on Windows, macOS or Linux:

```shell
git clone https://github.com/nooogle/CDS.CSharpScripting2.git
cd CDS.CSharpScripting2
dotnet run --project CDS.CSharpScript2.Avalonia.Sample
```

Pick a script from the **Example** list and press **Run**. The WinForms equivalent, on Windows, is `CDS.CSharpScript2.WinForms.Sample`.

## How it fits together

```mermaid
flowchart LR
    env["<b>ScriptEnvironment</b><br/>what scripts can use"]
    editor["<b>Editor control</b><br/>Avalonia or WinForms"]
    exe["<b>ExecutableScript</b><br/>compiled, ready to run"]
    out["<b>Result</b><br/>and console output"]
    app["<b>Your app's objects</b><br/>(globals)"]

    env --> editor
    editor -- "CompileAsync()" --> exe
    exe -- "RunAsync(globals)" --> out
    app <-. "script reads and changes" .-> exe
```

1. A `ScriptEnvironment` says which namespaces, assemblies and app objects a script may refer to.
2. The user writes a script in the editor, which uses the environment for completion and error checking.
3. Your app compiles the script, then runs it as often as you like.

Without an editor, your code supplies the script text and `ScriptExecutor` compiles it. The rest is the same.

> **Scripts are not sandboxed.** A script can do anything your app can, including reading files and using the network. Only run scripts you trust.

**On this page:** [Core engine](#core-engine) · [Avalonia editor](#avalonia-editor) · [WinForms editor](#scintilla-editor-winforms)

---

## Core Engine

### Simple execution

```csharp
using CDS.CSharpScript2;

// Create a context, apply a script, compile, and run
using var context = await ScriptContext.CreateAsync();
var ctx = context.ApplyScript("1 + 1");

var executor = new ScriptExecutor(ctx);
var executable = await executor.CompileAsync<int>();

int result = await executable.RunAsync<int>(); // 2
```

### With global variables

Globals expose host-application state to the script. Define a public class:

```csharp
public class MyGlobals
{
    public double X { get; set; }
    public double Y { get; set; }
}
```

Configure the environment with the globals type, then pass an instance at run time:

```csharp
var env = ScriptEnvironment.Default.WithGlobalType<MyGlobals>();

using var context = await ScriptContext.CreateAsync(env);
var ctx = context.ApplyScript("X * Y");

var executor = new ScriptExecutor(ctx);
var executable = await executor.CompileAsync<double>();

var globals = new MyGlobals { X = 3.0, Y = 4.0 };
double result = await executable.RunAsync<double>(globals); // 12.0
```

### With additional namespaces and references

`ScriptEnvironment` is immutable — each `With…` call returns a new instance:

```csharp
var env = ScriptEnvironment.Default
    .WithAdditionalNamespaceForType<System.Text.StringBuilder>()       // adds System.Text
    .WithAdditionalReferenceForType(typeof(MathNet.Numerics.Constants));     // adds MathNet.Numerics

using var context = await ScriptContext.CreateAsync(env);
var ctx = context.ApplyScript("""
    var sb = new StringBuilder();
    sb.Append("pi ≈ ");
    sb.Append(MathNet.Numerics.Constants.Pi);
    sb.ToString()
    """);

var executable = await new ScriptExecutor(ctx).CompileAsync<string>();
string result = await executable.RunAsync<string>();
```

### Checking for compilation errors

```csharp
var executable = await new ScriptExecutor(ctx).CompileAsync();

if (executable.HasErrors)
{
    foreach (var diag in executable.Diagnostics)
        Console.WriteLine(diag);
}
else
{
    await executable.RunAsync();
}
```

---

## Avalonia Editor

`CDS.CSharpScript2.AvaloniaEditor` is a cross-platform editor control with completion, call tips, hover info, live error checking and an F1 documentation panel.

```shell
dotnet add package CDS.CSharpScript2.AvaloniaEditor
```

Add it to a window:

```xml
<Window xmlns="https://github.com/avaloniaui"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        xmlns:editor="using:CDS.CSharpScript2.AvaloniaEditor"
        x:Class="MyApp.MainWindow">
  <editor:AvaloniaScriptEditor x:Name="ScriptEditor" />
</Window>
```

Then switch it on in the window's constructor:

```csharp
using CDS.CSharpScript2;

ScriptEditor.Environment = ScriptEnvironment.Default;
ScriptEditor.Script = "Console.WriteLine(\"Hello\");";
Closed += (_, _) => ScriptEditor.Dispose();   // releases compiler resources
```

The [Avalonia editor readme](CDS.CSharpScript2.AvaloniaEditor/readme.md) covers running scripts, sharing your app's objects with them, MVVM binding and the documentation panel. The [sample app](CDS.CSharpScript2.Avalonia.Sample) puts it all together.

---

## Scintilla Editor (WinForms)

`CDS.CSharpScript2.ScintillaEditor` provides a drop-in `UserControl` with live Roslyn analysis:

- Syntax highlighting (full Roslyn token classification)
- IntelliSense completion list
- Signature help (call tips)
- Hover tooltips with XML-doc summaries
- Error/warning squiggles and a live diagnostic list
- Find/Replace
- A `DocsPanel` companion control: F1 shows the full XML documentation for the symbol at the caret (see the [editor readme](CDS.CSharpScript2.ScintillaEditor/readme.md))
- Code folding with save/restore of the folded state
- Word wrap, on by default, with a `WordWrap` property to turn it off
- A ready-made `ScriptEditorPanel` that combines the editor, an output panel and the docs panel

Add the control to a form and wire up an environment:

```csharp
using CDS.CSharpScript2.ScintillaEditor;

var editor = new ScintillaScriptEditor();
editor.Dock = DockStyle.Fill;
Controls.Add(editor);

// Set the environment — live analysis starts immediately
editor.API.Environment = ScriptEnvironment.Default;
```

Compile and run the script the user has typed:

```csharp
var executable = await editor.API.CompileAsync();

if (!executable.HasErrors)
    await executable.RunAsync();
```

All scripting properties and methods are accessed through `editor.API` to keep them separate from the standard WinForms `Control` surface.

### Ready-made panel

Most hosts want the editor, an output area and the F1 docs panel together. `ScriptEditorPanel` is those three controls already wired up:

```csharp
var panel = new ScriptEditorPanel { Dock = DockStyle.Fill };
Controls.Add(panel);

panel.API.Environment = ScriptEnvironment.Default;
var executable = await panel.API.CompileAsync();
panel.Output.AppendLine(executable.HasErrors ? "Errors" : "OK");
panel.Theme = EditorTheme.Dark;   // editor, output and docs together
```

---

## Also in this repository

- `ConsoleTest`: the core engine used from a console app.
- `CDS.CSharpScript2.RTFEditor`: a simpler WinForms editor based on a rich text box. Not published to NuGet.
- [CONTRIBUTING.md](CONTRIBUTING.md): how to build, test and contribute.

## Attributions

Icons by [Flaticon Uicons](https://www.flaticon.com/uicons)
