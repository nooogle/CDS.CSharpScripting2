namespace CDS.CSharpScript2.Avalonia.Sample;

/// <summary>
/// The part of this app that scripts can see. Every public member is available in a script by
/// name, as if it were a local variable: <c>Temperatures.Average()</c>, <c>Message = "Hi"</c>.
/// </summary>
/// <remarks>
/// In your own app, put whatever scripts should read or control here. The class must be public.
/// Scripts run on a background thread, so do not touch UI controls directly from these members.
/// </remarks>
public class ScriptGlobals
{
    /// <summary>Data the app gives to the script.</summary>
    public IReadOnlyList<double> Temperatures { get; } = [18.5, 21.0, 19.5, 24.0, 22.0];

    /// <summary>A value the script gives back. The app shows it when the script finishes.</summary>
    public string? Message { get; set; }
}
