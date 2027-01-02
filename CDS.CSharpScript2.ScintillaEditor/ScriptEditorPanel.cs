using System.ComponentModel;
using CDS.CSharpScript2.Classification;

namespace CDS.CSharpScript2.ScintillaEditor;

/// <summary>
/// A ready-made scripting surface: a <see cref="ScintillaScriptEditor"/> above an
/// <see cref="RTFOutputPanel"/>, with a <see cref="DocsPanel"/> that appears when the user presses F1
/// in the editor and goes away when they close it. It opens to the right of both if there is room, and
/// otherwise between them, with a splitter to resize it.
/// </summary>
/// <remarks>
/// <para>
/// This is the composition most hosts want, already wired together: drop it on a form instead of
/// placing and connecting the three controls yourself. Hosts that need a different arrangement
/// (a docking pane, a tab, a floating documentation window) can still use the three controls
/// individually.
/// </para>
/// <para>
/// Use <see cref="API"/> for the script, its environment and compilation, <see cref="Output"/> to
/// write results, and <see cref="Theme"/> to restyle the whole surface in one go. As with the
/// individual controls, nothing here follows the OS theme on its own; set <see cref="Theme"/> when
/// the host's theme changes.
/// </para>
/// </remarks>
[Description("A C# script editor with an output panel and an F1 documentation panel.")]
public partial class ScriptEditorPanel : UserControl
{
    // Widths are in logical pixels. With less room than MinWidthForDocsBeside, docs beside the script
    // would leave both too narrow to read.
    private const int MinWidthForDocsBeside = 700;
    private const int MinScriptWidth = 300;
    private const int MinDocsWidth = 200;
    private const int SplitterSize = 6;

    // The share of the height that the editor has while the docs are not below it. The output has the rest.
    private const float ScriptHeightPercent = 200f / 3;
    private const float MinDocsShare = 0.2f;
    private const float MaxDocsShare = 0.8f;

    private const int SplitterIndex = 1;
    private const int DocsIndex = 2;

    private float _docsWidth = 300;

    // How much of the editor's height the docs take when they are below it.
    private float _docsShare = 0.5f;

    /// <summary>
    /// Initializes a new instance of the <see cref="ScriptEditorPanel"/> class.
    /// </summary>
    public ScriptEditorPanel()
    {
        InitializeComponent();

        // DocsPanel never shows or hides itself. Here it stays hidden
        // until the user asks for help (F1 in the editor) and is hidden again when they close it.
        docsPanel.Editor = scintillaScriptEditor;
        docsPanel.ShowRequested += (_, _) => ShowDocs();
        docsPanel.CloseRequested += (_, _) => docsPanel.Visible = false;
        docsPanel.VisibleChanged += (_, _) => UpdateDocsLayout();
        Resize += (_, _) => UpdateDocsLayout();
    }

    /// <summary>
    /// Gets the script editor control.
    /// </summary>
    /// <remarks>
    /// Most scripting work goes through <see cref="API"/>; use this for the editor's WinForms
    /// surface, such as <see cref="Control.Enabled"/> or its events.
    /// </remarks>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public ScintillaScriptEditor Editor => scintillaScriptEditor;

    /// <summary>
    /// Gets the editor's scripting API: the script text, environment, compilation, folds and events.
    /// </summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public ScintillaScriptEditor.ScintillaScriptEditorApi API => scintillaScriptEditor.API;

    /// <summary>
    /// Gets the output panel that script output and compiler messages are written to.
    /// </summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public RTFOutputPanel Output => outputPanel;

    /// <summary>
    /// Gets the documentation panel shown beside the editor.
    /// </summary>
    /// <remarks>
    /// The panel is already connected to the editor and shown or hidden by this control. It is
    /// exposed for hosts that need to reach it, for example to hide it by their own means: set
    /// <see cref="Control.Visible"/> to <see langword="false"/> and call <see cref="DocsPanel.Close"/>.
    /// </remarks>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public DocsPanel Docs => docsPanel;

    /// <summary>
    /// Gets or sets the theme applied to the editor, the output panel and the documentation panel.
    /// </summary>
    /// <remarks>
    /// The documentation panel follows the editor's theme by itself, so only the editor and the
    /// output panel are set directly. The default is <see cref="EditorTheme.Light"/>.
    /// </remarks>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public EditorTheme Theme
    {
        get => scintillaScriptEditor.Theme;
        set
        {
            scintillaScriptEditor.Theme = value;
            outputPanel.Theme = value;
        }
    }

    /// <summary>
    /// Gets or sets whether the editor and the output panel wrap long lines. When
    /// <see langword="false"/>, they scroll sideways. The default is <see langword="true"/>.
    /// </summary>
    /// <remarks>
    /// To wrap only one of them, set <see cref="ScintillaScriptEditor.WordWrap"/> on
    /// <see cref="Editor"/> or <see cref="RTFOutputPanel.WordWrap"/> on <see cref="Output"/>. This
    /// property then returns the editor's value. The documentation panel always wraps.
    /// </remarks>
    [Category("CDS")]
    [Description("True to wrap long lines in the editor and the output, false to scroll sideways.")]
    [DefaultValue(true)]
    public bool WordWrap
    {
        get => scintillaScriptEditor.WordWrap;
        set
        {
            scintillaScriptEditor.WordWrap = value;
            outputPanel.WordWrap = value;
        }
    }

    private bool HasRoomForDocsBeside => ClientSize.Width >= ToDevice(MinWidthForDocsBeside);

    private float ToDevice(float logicalPixels) => logicalPixels * DeviceDpi / 96f;

    private float ToLogical(float devicePixels) => devicePixels * 96f / DeviceDpi;

    private void ShowDocs()
    {
        docsPanel.Visible = true;

        // Docs below the script halve its height, which can hide the very line they are about.
        scintillaScriptEditor.ScrollCaretIntoView();
    }

    /// <summary>
    /// Puts the docs to the right of the editor and output, or between them if the control is narrow,
    /// and gives their space back while they are hidden.
    /// </summary>
    private void UpdateDocsLayout()
    {
        var isShown = docsPanel.Visible;
        var isBeside = isShown && HasRoomForDocsBeside;
        var isBelow = isShown && !isBeside;

        tableLayoutPanel.SuspendLayout();

        SetAbsolute(tableLayoutPanel.ColumnStyles[SplitterIndex], isBeside ? ToDevice(SplitterSize) : 0);
        SetAbsolute(tableLayoutPanel.ColumnStyles[DocsIndex], isBeside ? ToDevice(LimitDocsWidth(_docsWidth)) : 0);

        var docsPercent = isBelow ? ScriptHeightPercent * _docsShare : 0;
        tableLayoutPanel.RowStyles[0].Height = ScriptHeightPercent - docsPercent;
        tableLayoutPanel.RowStyles[SplitterIndex].Height = isBelow ? ToDevice(SplitterSize) : 0;
        tableLayoutPanel.RowStyles[DocsIndex].SizeType = isBelow ? SizeType.Percent : SizeType.Absolute;
        tableLayoutPanel.RowStyles[DocsIndex].Height = docsPercent;

        // Left where they are while hidden, as they take no space there.
        if (isShown)
        {
            Place(docsSplitter, SplitterIndex, isBeside);
            Place(docsPanel, DocsIndex, isBeside);
            docsSplitter.Cursor = isBeside ? Cursors.VSplit : Cursors.HSplit;

            // On a scaled display WinForms scales the visible editor's margin twice but the hidden docs'
            // once, which would leave their edges out of line.
            docsPanel.Margin = scintillaScriptEditor.Margin;
        }

        docsSplitter.Visible = isShown;
        tableLayoutPanel.ResumeLayout();
    }

    private static void SetAbsolute(ColumnStyle column, float width)
    {
        column.SizeType = SizeType.Absolute;
        column.Width = width;
    }

    private void Place(Control control, int index, bool isBeside)
    {
        tableLayoutPanel.SetRowSpan(control, isBeside ? tableLayoutPanel.RowCount : 1);
        tableLayoutPanel.SetCellPosition(
            control,
            isBeside ? new TableLayoutPanelCellPosition(index, 0) : new TableLayoutPanelCellPosition(0, index));
    }

    // The minimum wins if the control is too small for both.
    private float LimitDocsWidth(float width) =>
        Math.Max(MinDocsWidth, Math.Min(width, ToLogical(tableLayoutPanel.Width) - MinScriptWidth));

    private void DocsSplitter_MouseMove(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) { return; }

        var mouse = tableLayoutPanel.PointToClient(docsSplitter.PointToScreen(e.Location));

        if (HasRoomForDocsBeside)
        {
            // A right-to-left host mirrors the columns, which puts the docs on the left.
            var isMirrored = tableLayoutPanel.RightToLeft == RightToLeft.Yes;
            _docsWidth = LimitDocsWidth(ToLogical(isMirrored ? mouse.X : tableLayoutPanel.Width - mouse.X));
        }
        else
        {
            float height = docsPanel.Bottom - scintillaScriptEditor.Top;
            if (height <= 0) { return; }

            _docsShare = Math.Max(MinDocsShare, Math.Min((docsPanel.Bottom - mouse.Y) / height, MaxDocsShare));
        }

        UpdateDocsLayout();
    }
}
