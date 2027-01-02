using System.ComponentModel;
using System.Runtime.InteropServices;
using CDS.CSharpScript2.Documentation;

namespace CDS.CSharpScript2.ScintillaEditor;

/// <summary>
/// The docs panel's read-only text body: it knows where its links are, shows a hand over them,
/// lets the keyboard and assistive technology follow them, and hides the text caret.
/// </summary>
internal sealed class DocTextBox : RichTextBox
{
    private const int WmSetFocus = 0x0007;
    private const int WmKeyDown = 0x0100;
    private const int WmKeyUp = 0x0101;
    private const int WmLButtonDown = 0x0201;
    private const int WmLButtonUp = 0x0202;
    private const int EmGetScrollPos = 0x0400 + 221;
    private const int EmSetScrollPos = 0x0400 + 222;

    private const int EmSetCharFormat = 0x0400 + 68;
    private const int ScfSelection = 1;
    private const int CfmLink = 0x20;
    private const int WmReflectNotify = 0x2000 + 0x004E;
    private const int EnLink = 0x070B;
    private const int EmClickLink = 0x0400 + 254;

    private IReadOnlyList<DocLinkSpan> _links = [];
    private int _focusedLink = -1;

    public DocTextBox()
    {
        ReadOnly = true;
        BorderStyle = BorderStyle.None;
        DetectUrls = false;
        ScrollBars = RichTextBoxScrollBars.Vertical;
        WordWrap = true;
        Cursor = Cursors.IBeam;
    }

    /// <summary>Raised when a link is followed with the mouse, the keyboard or UI Automation.</summary>
    public event EventHandler<DocTarget>? DocLinkClicked;

    /// <summary>Gets or sets the links in the current text.</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal IReadOnlyList<DocLinkSpan> Links
    {
        get => _links;
        set
        {
            _focusedLink = -1;
            _links = value;
            if (IsHandleCreated)
            {
                MarkLinks();
            }
        }
    }

    /// <inheritdoc/>
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        MarkLinks();
    }

    private void MarkLinks()
    {
        if (_links.Count == 0)
        {
            return;
        }

        // Underlining alone leaves UI Automation with plain text. Mark just these ranges
        // as links so Rich Edit exposes named hyperlinks without losing its Text pattern.
        using var redraw = new RedrawSuspender(this);
        var start = SelectionStart;
        var length = SelectionLength;
        var format = new CharacterFormat
        {
            Size = Marshal.SizeOf<CharacterFormat>(),
            Mask = CfmLink,
            Effects = CfmLink,
        };
        foreach (var link in _links)
        {
            Select(link.Start, link.Length);
            SendMessage(Handle, EmSetCharFormat, new IntPtr(ScfSelection), ref format);
        }

        Select(start, length);
    }

    /// <summary>Gets or sets how far the text is scrolled, in pixels from the top.</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int ScrollOffset
    {
        get
        {
            var point = default(Point);
            if (IsHandleCreated)
            {
                SendMessage(Handle, EmGetScrollPos, IntPtr.Zero, ref point);
            }

            return point.Y;
        }

        set
        {
            if (IsHandleCreated)
            {
                var point = new Point(0, value);
                SendMessage(Handle, EmSetScrollPos, IntPtr.Zero, ref point);
            }
        }
    }

    /// <summary>Finds the link under a point in the control's client area.</summary>
    /// <param name="location">The point to test.</param>
    /// <param name="target">The link's target, when there is one.</param>
    /// <returns><see langword="true"/> when the point is over a link.</returns>
    public bool TryGetLinkAt(Point location, out DocTarget target)
    {
        if (_links.Count > 0 && TextLength > 0)
        {
            var index = GetCharIndexFromPosition(location);
            foreach (var link in _links)
            {
                if (link.Contains(index) && IsOverCharacter(index, location))
                {
                    target = link.Target;
                    return true;
                }
            }
        }

        target = null!;
        return false;
    }

    /// <summary>
    /// Whether <paramref name="location"/> is actually over the character at <paramref name="index"/>.
    /// <see cref="RichTextBox.GetCharIndexFromPosition"/> returns the nearest character, so empty space
    /// beside the end of a line or below the text would otherwise count as the last character there.
    /// </summary>
    private bool IsOverCharacter(int index, Point location)
    {
        var start = GetPositionFromCharIndex(index);
        var lineHeight = Font.Height + 4;
        if (location.Y < start.Y - 2 || location.Y >= start.Y + lineHeight || location.X < start.X)
        {
            return false;
        }

        // Within a line the next character's left edge is this one's right edge. At the end of a line
        // there is no such edge, so allow about one character's width.
        var next = GetPositionFromCharIndex(index + 1);
        var right = next.Y == start.Y && next.X > start.X ? next.X : start.X + Font.Height;
        return location.X < right;
    }

    /// <inheritdoc/>
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Tab || keyData == (Keys.Shift | Keys.Tab))
        {
            var next = FindNextLink(forwards: keyData == Keys.Tab);
            if (next >= 0 && next < _links.Count)
            {
                var link = _links[next];
                Select(link.Start, link.Length);
                ScrollToCaret();
                _focusedLink = next;
                return true;
            }

            // Let normal tab order take focus out of the document at either end.
        }
        else if (keyData == Keys.Enter && _focusedLink >= 0)
        {
            DocLinkClicked?.Invoke(this, _links[_focusedLink].Target);
            return true;
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    /// <summary>
    /// Finds the link to move to, or an index outside the list when there is none that way. With no link
    /// focused it searches from the caret, so Shift+Tab from the top of the page leaves the document
    /// instead of wrapping to the last link.
    /// </summary>
    private int FindNextLink(bool forwards)
    {
        if (_focusedLink >= 0)
        {
            return forwards ? _focusedLink + 1 : _focusedLink - 1;
        }

        var following = 0;
        while (following < _links.Count && _links[following].Start < SelectionStart)
        {
            following++;
        }

        return forwards ? following : following - 1;
    }

    /// <inheritdoc/>
    protected override void OnSelectionChanged(EventArgs e)
    {
        // A selection made by the reader is not a keyboard-focused link.
        _focusedLink = -1;
        base.OnSelectionChanged(e);
    }

    /// <inheritdoc/>
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var cursor = TryGetLinkAt(e.Location, out _) ? Cursors.Hand : Cursors.IBeam;
        if (!ReferenceEquals(Cursor, cursor))
        {
            Cursor = cursor;
        }
    }

    /// <inheritdoc/>
    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (e.Button == MouseButtons.Left && SelectionLength == 0 && TryGetLinkAt(e.Location, out var target))
        {
            DocLinkClicked?.Invoke(this, target);
        }
    }

    /// <inheritdoc/>
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmReflectNotify && m.LParam != IntPtr.Zero &&
            Marshal.PtrToStructure<NotificationHeader>(m.LParam).Code == EnLink)
        {
            var notification = Marshal.PtrToStructure<LinkNotification>(m.LParam);
            // Rich Edit sends EN_LINK with EM_CLICKLINK for UI Automation Invoke. Mouse
            // clicks still go through OnMouseClick so dragging to select never navigates.
            if (notification.Message == EmClickLink)
            {
                foreach (var link in _links)
                {
                    if (link.Contains(notification.Start))
                    {
                        // Following the link replaces the text, and Rich Edit is still using the link's
                        // range: doing it now makes the Invoke call fail.
                        var target = link.Target;
                        BeginInvoke(() => DocLinkClicked?.Invoke(this, target));
                        break;
                    }
                }
            }

            if (notification.Message == EmClickLink || notification.Message == WmLButtonDown)
            {
                m.Result = IntPtr.Zero;
                return;
            }
        }

        base.WndProc(ref m);
        if (m.Msg == WmSetFocus || m.Msg == WmKeyDown || m.Msg == WmKeyUp || m.Msg == WmLButtonDown || m.Msg == WmLButtonUp)
        {
            HideCaret(Handle);
        }
    }

    /// <inheritdoc/>
    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);

        // Loading a new page can bring the caret back while the box has focus.
        if (Focused)
        {
            HideCaret(Handle);
        }
    }

    // Only the first three fields of CHARFORMAT2W are used to set CFE_LINK.
    [StructLayout(LayoutKind.Sequential, Size = 116)]
    private struct CharacterFormat
    {
        public int Size;
        public int Mask;
        public int Effects;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NotificationHeader
    {
        public IntPtr Window;
        public IntPtr Id;
        public int Code;
    }

    // RichEdit.h packs ENLINK on four-byte boundaries, but NMHDR has native alignment.
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct LinkNotification
    {
        public NotificationHeader Header;
        public int Message;
        public IntPtr WParam;
        public IntPtr LParam;
        public int Start;
        public int End;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, ref CharacterFormat format);

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, ref Point lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool HideCaret(IntPtr hWnd);
}
