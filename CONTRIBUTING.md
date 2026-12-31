# Contributing

## Build and test

```powershell
dotnet restore
dotnet build --configuration Release
dotnet test --project UnitTests/UnitTests.csproj --configuration Release
```

The full solution includes WinForms and .NET Framework projects, so it needs Windows. The core
engine and the Avalonia editor can be worked on from Windows, macOS or Linux:

```shell
dotnet run --project CDS.CSharpScript2.Avalonia.Sample
dotnet test --project CDS.CSharpScript2.Avalonia.UITests
```

The Avalonia tests drive the real sample window without needing a display.

CI runs the same steps on every push/PR via `.github/workflows/ci.yml`.

## Coding conventions

Follow these conventions:

- Allman braces, file-scoped namespaces
- Nullable reference types enabled; annotate all public APIs
- `PascalCase` public members, `_camelCase` private fields, `s_camelCase` statics
- Async methods end in `Async`; include `CancellationToken` for I/O-bound operations
- No default parameters on public APIs — use overloads
- XML-doc all public types, properties, and methods
- One public type per file; filename matches the type name

## Pull requests

- Open an issue first for non-trivial changes.
- Keep PRs focused — one concern per PR.
- All tests must pass. Add tests for new behaviour.
- Public API changes require XML-doc updates.
