using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using CDS.CSharpScript2.Documentation;

namespace CDS.CSharpScript2.AvaloniaEditor;

/// <summary>
/// A clickable reference to another documentation page: text in the link colour with a hand
/// cursor, underlined under the pointer or when focused. A left click, Enter or UI Automation raises
/// the bubbling <see cref="ClickEvent"/>, which the panel handles once for all its links.
/// </summary>
internal sealed class DocLink : TextBlock
{
    /// <summary>Raised when the link is followed with the mouse, the keyboard or UI Automation.</summary>
    public static readonly RoutedEvent<RoutedEventArgs> ClickEvent =
        RoutedEvent.Register<DocLink, RoutedEventArgs>(nameof(Click), RoutingStrategies.Bubble);

    private bool _pressed;

    public DocLink(string text, DocTarget target)
    {
        Text = text;
        Target = target;
        Cursor = new Cursor(StandardCursorType.Hand);
        Focusable = true;
    }

    /// <summary>Raised when the link is followed with the mouse, the keyboard or UI Automation.</summary>
    public event EventHandler<RoutedEventArgs>? Click
    {
        add => AddHandler(ClickEvent, value);
        remove => RemoveHandler(ClickEvent, value);
    }

    /// <summary>The page the link leads to.</summary>
    public DocTarget Target { get; }

    /// <summary>Raises <see cref="Click"/>, as if the reader had clicked the link.</summary>
    internal void Follow() => RaiseEvent(new RoutedEventArgs(ClickEvent, this));

    protected override AutomationPeer OnCreateAutomationPeer() => new DocLinkAutomationPeer(this);

    protected override Size MeasureOverride(Size availableSize)
    {
        var size = base.MeasureOverride(availableSize);

        // Inside a paragraph (an InlineUIContainer) the link sits on the line's baseline by its
        // bottom edge unless it reports its own baseline; report it so its text lines up.
        if (TextLayout.TextLines.Count > 0)
        {
            BaselineOffset = TextLayout.TextLines[0].Baseline + Padding.Top;
        }

        return size;
    }

    protected override void OnPointerEntered(PointerEventArgs e)
    {
        base.OnPointerEntered(e);
        UpdateUnderline();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        UpdateUnderline();
        _pressed = false;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            _pressed = true;
            e.Handled = true;
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_pressed && e.InitialPressMouseButton == MouseButton.Left)
        {
            _pressed = false;
            e.Handled = true;
            Follow();
        }
    }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        UpdateUnderline();
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        UpdateUnderline();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None)
        {
            e.Handled = true;
            Follow();
        }
    }

    private void UpdateUnderline()
    {
        TextDecorations = IsPointerOver || IsFocused ? Avalonia.Media.TextDecorations.Underline : null;
    }
}
