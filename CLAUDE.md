# CLAUDE.md

A Roslyn-powered C# scripting engine with WinForms and Avalonia editor controls, shipped as NuGet packages.
`README.md` and `CDS.CSharpScript2/readme.md` cover use and the main types.

## Commands

```bash
dotnet build
dotnet test --project UnitTests                            # Windows: targets net48 and net10.0-windows
dotnet test --project CDS.CSharpScript2.Avalonia.UITests   # headless, runs on any OS
dotnet run --project CDS.CSharpScript2.Avalonia.Sample
```

Add `--filter "FullyQualifiedName~<text>"` to run matching tests only. `UITests` (FlaUI) drives a real WinForms
window, so it needs a Windows desktop, runs with `dotnet run --project UITests`, and is not in CI.

## Rules

- The core engine, the WinForms editors and `UnitTests` also target `net48`, so code that compiles only on .NET 10
  breaks the build. The Avalonia projects are .NET 10 only and cross-platform.
- `ScriptEnvironment` is the single source of truth for how a script compiles. `ScriptAnalyser` (editor) and
  `ScriptExecutor` (run) use different Roslyn APIs, so a setting made in only one of them shows errors in the editor
  on code that runs, or the reverse. Add a case to `UT_EditorExecutionParity` for each language or directive feature.
- Only the `ScriptContext` from `CreateAsync` owns the workspace. Dispose that one, never those from `ApplyScript`.
- Create a new `ScriptAnalyser` whenever the context changes. `ScriptExecutor` is for running, not for each keystroke.
- `ScriptCompiler`, `CompiledScript` and `ScriptRunner` stay `internal`: they are not part of the package's API.
- A new package also needs pack, SBOM and attestation steps in `release.yml`.
- Public APIs use overloads, not default parameters, and have XML docs. Library code uses `ConfigureAwait(false)`.
- Tests use MSTest with AwesomeAssertions, not FluentAssertions. Test editor logic without a UI through
  `VirtualScriptEditor`; the WinForms editors have no direct tests.
- British English in comments, docs and UI text.
