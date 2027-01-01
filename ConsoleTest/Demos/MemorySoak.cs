using System.Diagnostics;
using CDS.CSharpScript2;
using Microsoft.CodeAnalysis;

namespace ConsoleTest.Demos;

internal static class MemorySoak
{
    internal static async Task<int> RunAsync(string[] args)
    {
        if (args.Length != 3 || args[1] is not ("edit" or "run") ||
            !int.TryParse(args[2], out int iterations) || iterations <= 0)
        {
            Console.Error.WriteLine("Usage: ConsoleTest --soak <edit|run> <positive iteration count>");
            return 2;
        }

        bool execute = args[1] == "run";
        using var process = Process.GetCurrentProcess();
        Console.Error.WriteLine($"Memory soak: {args[1]}, process {process.Id}, {iterations} iterations");

        // Keep the first Roslyn load and JIT costs out of the baseline.
        await ExerciseAsync(0, execute);
        var watch = Stopwatch.StartNew();
        Console.WriteLine("iteration,elapsed_ms,managed_bytes,private_bytes,gen2_collections,assemblies");
        Report(0);
        for (int i = 0; i < iterations; ++i)
        {
            int iteration = i + 1;
            await ExerciseAsync(iteration, execute);
            if (iteration % 100 == 0 || iteration == iterations)
                Report(iteration);
        }

        return 0;

        void Report(int iteration)
        {
            process.Refresh();
            Console.WriteLine($"{iteration},{watch.ElapsedMilliseconds},{GC.GetTotalMemory(false)}," +
                $"{process.PrivateMemorySize64},{GC.CollectionCount(2)},{AppDomain.CurrentDomain.GetAssemblies().Length}");
        }
    }

    // Only the root owns the workspace. Do not retain the document, diagnostics
    // or executable between iterations in the profiler's process.
    private static async Task ExerciseAsync(int iteration, bool execute)
    {
        using var root = await ScriptContext.CreateAsync();
        var context = root.ApplyScript($"return {iteration};");
        var diagnostics = await new ScriptAnalyser(context).GetDiagnosticsAsync();
        var error = diagnostics.FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error);
        if (error != null)
            throw new InvalidOperationException($"Analysis failed at iteration {iteration}: {error}");

        if (execute)
        {
            var executable = await new ScriptExecutor(context).CompileAsync<int>();
            if (executable.HasErrors || await executable.RunAsync<int>() != iteration)
                throw new InvalidOperationException($"Execution failed at iteration {iteration}.");
        }
    }
}
