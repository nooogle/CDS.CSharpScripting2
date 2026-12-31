using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;

namespace CDS.CSharpScript2.AvaloniaEditor;

/// <summary>
/// Presents a <see cref="DocLink"/> to assistive technology as a named hyperlink that can be followed,
/// rather than as the plain text its base class would report.
/// </summary>
internal sealed class DocLinkAutomationPeer : TextBlockAutomationPeer, IInvokeProvider
{
    public DocLinkAutomationPeer(DocLink owner)
        : base(owner)
    {
    }

    /// <inheritdoc/>
    public void Invoke()
    {
        EnsureEnabled();
        ((DocLink)Owner).Follow();
    }

    /// <inheritdoc/>
    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Hyperlink;

    /// <inheritdoc/>
    protected override bool IsControlElementCore() => true;
}
