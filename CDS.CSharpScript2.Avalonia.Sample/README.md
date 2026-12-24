# Avalonia sample

A small app for writing and running C# scripts, using `CDS.CSharpScript2.AvaloniaEditor`.

```shell
dotnet run --project CDS.CSharpScript2.Avalonia.Sample
```

(Run that from the root of the repository.) Work through the **Example** list from top to bottom:
each script explains itself in its comments.

## Reading the code

| Read | To see |
|------|--------|
| 1. `MainWindow.axaml` | The layout: editor, output, problems list and documentation panel |
| 2. `MainWindow.axaml.cs` | Setting up the editor, and showing errors |
| 3. `ScriptRunner.cs` | Compiling and running a script, and capturing its output. Copy this into your own app |
| 4. `ScriptGlobals.cs` | The app's data that scripts can use |

`ExampleScript.cs` holds the example scripts. `App.axaml` and `Program.cs` are
ordinary Avalonia start-up code, with nothing specific to the editor.

The [editor readme](../CDS.CSharpScript2.AvaloniaEditor/readme.md) explains each feature step by step.
