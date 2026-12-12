using OldSchoolForms.Ui.Core;
using OldSchoolForms.Ui.Theming;
using OldSchoolForms.Ui.Html;
using Graphics = OldSchoolForms.Ui.Rendering.Graphics;

namespace OldSchoolForms.Ui.Controls.Advanced;

/// <summary>
/// A WYSIWYG HTML editor control with full formatting support.
/// Supports bold, italic, underline, strikethrough, font families, font sizes,
/// text colors, lists, tables, images, hyperlinks, and horizontal rules.
/// Uses SkiaSharp for rendering and HtmlAgilityPack for HTML import/export.
/// </summary>
[ToolboxIcon("OldSchoolForms.Ui.Resources.Icons.Controls.ctrl_html.svg")]
public class HtmlBox : Control
{
    private readonly RichTextEngine _engine = new();
    private string _htmlBacking = string.Empty;
    private string _lastComputedHtml = string.Empty;
    private bool _readOnly;
    private LinkBehavior _linkBehavior = LinkBehavior.RaiseEvent;
    private static readonly int CursorBlinkInterval = 530;

    /// <inheritdoc />
    protected internal override bool WantsCursorBlink => !_readOnly;

    // Cached layout
    private List<VisualLine>? _cachedLines;
    private float _cachedAvailableWidth;
    private float _cachedZoom;
    private float _documentWidth;
    private float _documentHeight;
    private bool _layoutDirty = true;

    // Cursor screen position
    private int _cursorScreenX;
    private int _cursorScreenY;
    private bool _cursorScreenValid;
    private int _preferredX = -1;

    // Ctrl key state for link activation
    private bool _ctrlPressed;
    private bool _lastWasLink;

    // Toolbar
    private bool _showToolbar;
    private bool _toolbarColorPickerOpen;
    private int _toolbarColorPickerIndex = -1;
    private bool _toolbarFontPopupOpen;
    private bool _toolbarSizePopupOpen;
    private int _toolbarHoverButton = -1;
    private int _toolbarPopupHover = -1;
    // Vertical scroll offset (base units, unscaled) of the font family popup list.
    private int _toolbarFontPopupScroll;
    private Dictionary<string, SvgImage?>? _toolbarIcons;

    // Toolbar geometry and content constants (base units, scaled by zoom at render/hit-test time)
    private const int ToolbarButtonCount = 14;
    private const int ToolbarPopupPadding = 4;
    private const int ToolbarPopupItemHeight = 22;
    private const int ToolbarColorCellSize = 26;
    private const int ToolbarColorColumns = 4;
    private const int ToolbarSizeItemWidth = 36;
    private const int ToolbarSizeColumns = 2;

    /// <summary>Toolbar SVG icon file names, indexed by button id (0-11).</summary>
    private static readonly string[] ToolbarIconFiles =
    {
        "tb_bold", "tb_italic", "tb_underline", "tb_strike",
        "tb_bulletlist", "tb_numberedlist", "tb_indent", "tb_outdent",
        "tb_alignleft", "tb_aligncenter", "tb_alignright", "tb_color"
    };

    /// <summary>Fallback font families used when system font enumeration yields nothing (e.g. headless environments).</summary>
    private static readonly string[] ToolbarFontFallback =
    {
        "Arial", "Times New Roman", "Courier New", "Verdana", "Helvetica"
    };

    private static string[]? _cachedToolbarFontNames;

    /// <summary>
    /// Gets the font families offered in the toolbar font dropdown. Only fonts that are
    /// actually installed on the system are listed (enumerated via <see cref="FontManager"/>),
    /// so every entry the user can pick is guaranteed to render with its own typeface.
    /// Falls back to a small default list when enumeration is unavailable.
    /// </summary>
    internal static string[] ToolbarFontNames => _cachedToolbarFontNames ??= BuildToolbarFontNames();

    /// <summary>
    /// Builds the toolbar font list from the installed system fonts.
    /// </summary>
    /// <returns>Alphabetically sorted array of installed font family names, or the fallback list when enumeration yields nothing.</returns>
    private static string[] BuildToolbarFontNames()
    {
        try
        {
            var families = FontManager.GetFontFamilies();
            if (families.Length > 0)
                return families;
        }
        catch
        {
            // Fall through to the default list when font enumeration is unavailable.
        }
        return ToolbarFontFallback;
    }

    /// <summary>Font sizes (in points) offered in the toolbar size dropdown.</summary>
    private static readonly string[] ToolbarFontSizes =
    {
        "8", "9", "10", "11", "12", "14", "16", "18", "20", "24", "28", "36"
    };

    /// <summary>Colors offered in the toolbar color picker popup.</summary>
    private static readonly Color[] ToolbarColors =
    {
        Color.FromArgb(0, 0, 0), Color.FromArgb(255, 0, 0), Color.FromArgb(0, 128, 0), Color.FromArgb(0, 0, 255),
        Color.FromArgb(255, 255, 0), Color.FromArgb(255, 165, 0), Color.FromArgb(255, 0, 255), Color.FromArgb(0, 255, 255),
        Color.FromArgb(128, 128, 128), Color.FromArgb(255, 192, 203), Color.FromArgb(173, 216, 230), Color.FromArgb(255, 228, 181)
    };

    /// <summary>Identifies which toolbar popup is currently open.</summary>
    private enum ToolbarPopupKind
    {
        /// <summary>The text color picker popup.</summary>
        ToolbarPopupColor,
        /// <summary>The font family dropdown popup.</summary>
        ToolbarPopupFont,
        /// <summary>The font size dropdown popup.</summary>
        ToolbarPopupSize
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="HtmlBox"/> class.
    /// </summary>
    public HtmlBox()
    {
        var theme = ThemeManager.CurrentTheme;
        _backColor = theme.TextBoxBackground;
        _foreColor = theme.TextBoxText;
        Size = new Size(300, 200);
        TabStop = true;
        _engine.InitFromHtml(string.Empty);
    }

    /// <summary>
    /// Gets or sets the HTML content of the editor.
    /// </summary>
    public string Html
    {
        get
        {
            var html = _engine.ToHtml();
            if (html != _lastComputedHtml)
            {
                _lastComputedHtml = html;
                ContentChanged?.Invoke(this, EventArgs.Empty);
            }
            return html;
        }
        set
        {
            if (value != _htmlBacking)
            {
                _htmlBacking = value ?? string.Empty;
                _lastComputedHtml = string.Empty;
                _engine.InitFromHtml(_htmlBacking);
                InvalidateLayout();
                Invalidate();
            }
        }
    }

    /// <summary>
    /// Gets or sets whether the editor is read-only.
    /// </summary>
    public bool ReadOnly
    {
        get => _readOnly;
        set
        {
            if (_readOnly != value)
            {
                _readOnly = value;
                Invalidate();
            }
        }
    }

    /// <summary>
    /// Gets or sets whether the formatting toolbar is shown.
    /// </summary>
    public bool ShowToolbar
    {
        get => _showToolbar;
        set
        {
            if (_showToolbar != value)
            {
                _showToolbar = value;
                InvalidateLayout();
                Invalidate();
            }
        }
    }

    /// <summary>
    /// Gets or sets the link behavior when a link is clicked.
    /// </summary>
    public LinkBehavior LinkBehavior
    {
        get => _linkBehavior;
        set => _linkBehavior = value;
    }

    /// <summary>Occurs when the HTML content changes.</summary>
    public event EventHandler? ContentChanged;

    /// <summary>Occurs when a link is clicked.</summary>
    public event EventHandler<HtmlLinkEventArgs>? LinkClick;

    /// <summary>Occurs when HTML parsing encounters errors.</summary>
#pragma warning disable CS0067
    public event EventHandler<HtmlErrorEventArgs>? ParseError;
#pragma warning restore CS0067

    // --- Formatting state queries ---

    /// <summary>Gets whether the text at the cursor is bold.</summary>
    public bool IsBold => _engine.GetFontStyleAtCursor().HasFlag(FontStyle.Bold);

    /// <summary>Gets whether the text at the cursor is italic.</summary>
    public bool IsItalic => _engine.GetFontStyleAtCursor().HasFlag(FontStyle.Italic);

    /// <summary>Gets whether the text at the cursor is underlined.</summary>
    public bool IsUnderline => _engine.GetFontStyleAtCursor().HasFlag(FontStyle.Underline);

    /// <summary>Gets whether the text at the cursor is struck through.</summary>
    public bool IsStrikeout => _engine.GetFontStyleAtCursor().HasFlag(FontStyle.Strikeout);

    /// <summary>Gets the font family at the cursor.</summary>
    public string FontName => _engine.GetFontFamilyAtCursor();

    /// <summary>Gets the font size at the cursor.</summary>
    public float FontSizeValue => _engine.GetFontSizeAtCursor();

    /// <summary>Gets debug info about the cursor position.</summary>
    public string CursorDebug =>
        $"B:{_engine.CursorBlock} C:{_engine.CursorContent} O:{_engine.CursorOffset}" +
        (_engine.CursorCell >= 0 ? $" Cell:{_engine.CursorCell}" : "");

    /// <summary>
    /// Applies a formatting command.
    /// </summary>
    public void ApplyFormat(string formatType)
    {
        switch (formatType)
        {
            case "bold": _engine.ToggleBold(); break;
            case "italic": _engine.ToggleItalic(); break;
            case "underline": _engine.ToggleUnderline(); break;
            case "strikethrough": _engine.ToggleStrikeout(); break;
            case "insertParagraph": _engine.InsertParagraph(); break;
            case "insertLineBreak": _engine.InsertLineBreak(); break;
            case "insertHorizontalRule": _engine.InsertHorizontalRule(); break;
            case "insertUnorderedList": _engine.ToggleUnorderedList(); break;
            case "insertOrderedList": _engine.ToggleOrderedList(); break;
            case "createLink": _engine.CreateLink(); break;
            case "insertImage": _engine.InsertImage(); break;
            case "indent": _engine.IndentBlock(); break;
            case "outdent": _engine.OutdentBlock(); break;
        }

        InvalidateLayout();
        Invalidate();
        ContentChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Applies a formatting command with a value.
    /// </summary>
    public void ApplyFormat(string command, string value)
    {
        switch (command)
        {
            case "fontName":
                _engine.ApplyFontFamily(value);
                break;
            case "fontSize":
                if (float.TryParse(value, out var fs))
                    _engine.ApplyFontSize(fs);
                break;
            case "foreColor":
                var color = ParseColor(value);
                if (!color.Equals(Color.Empty))
                    _engine.ApplyForeColor(color);
                break;
            case "backColor":
                var bcolor = ParseColor(value);
                if (!bcolor.Equals(Color.Empty))
                    _engine.ApplyBackColor(bcolor);
                break;
            case "align":
                if (Enum.TryParse<BlockAlignment>(value, true, out var align))
                    _engine.ApplyAlignment(align);
                break;
        }

        InvalidateLayout();
        Invalidate();
        ContentChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Inserts a table with the specified number of rows and columns at the cursor position.</summary>
    /// <param name="rows">The number of rows.</param>
    /// <param name="cols">The number of columns.</param>
    public void InsertTable(int rows, int cols)
    {
        _engine.InsertTable(rows, cols);
        InvalidateLayout();
        Invalidate();
        ContentChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Adds a new row after the current cursor row in the table.</summary>
    public void AddTableRow()
    {
        _engine.AddRow();
        InvalidateLayout();
        Invalidate();
        ContentChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Removes the row at the current cursor position in the table.</summary>
    public void RemoveTableRow()
    {
        _engine.RemoveRow();
        InvalidateLayout();
        Invalidate();
        ContentChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Adds a new column after the current cursor column in the table.</summary>
    public void AddTableColumn()
    {
        _engine.AddColumn();
        InvalidateLayout();
        Invalidate();
        ContentChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Removes the column at the current cursor position in the table.</summary>
    public void RemoveTableColumn()
    {
        _engine.RemoveColumn();
        InvalidateLayout();
        Invalidate();
        ContentChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Draws a cursor at the current cursor position.</summary>
    public void ShowCursor() => Invalidate();

    private static Color ParseColor(string val)
    {
        val = val.Trim().TrimStart('#');
        if (val.Length == 6 && int.TryParse(val, System.Globalization.NumberStyles.HexNumber, null, out var rgb))
            return Color.FromArgb((rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);
        return Color.Empty;
    }

    /// <inheritdoc/>
    public override void OnThemeChanged(Theme newTheme)
    {
        if (!_backColorSet) _backColor = newTheme.TextBoxBackground;
        if (!_foreColorSet) _foreColor = newTheme.TextBoxText;
        InvalidateLayout();
        Invalidate();
    }

    /// <inheritdoc/>
    public override void Render(Graphics g)
    {
        if (!Visible) return;

        g.FillRectangle(BackColor, 0, 0, Width, Height);

        if (Focused)
            g.DrawRectangle(ThemeManager.CurrentTheme.TextBoxFocusBorder, 0, 0, Width, Height, ThemeManager.CurrentTheme.ControlBorderWidth);
        else
            g.DrawRectangle(ThemeManager.CurrentTheme.TextBoxBorder, 0, 0, Width, Height, ThemeManager.CurrentTheme.ControlBorderWidth);

        float zoom = g.Zoom;
        int toolbarHeight = ShowToolbar ? (int)(28 * zoom) : 0;
        if (toolbarHeight > 0)
        {
            RenderToolbar(g, zoom, toolbarHeight);
        }
        EnsureLayout(Width, zoom);

        int contentOffsetY = toolbarHeight;

        if (_cachedLines == null)
        {
            if (toolbarHeight > 0)
                RenderToolbarPopups(g, zoom, toolbarHeight);
            return;
        }

        _cursorScreenValid = false;
        int cursorFlat = _engine.CursorFlatIndex;
        int selStart = Math.Min(_engine.CursorFlatIndex, _engine.SelectionFlatIndex);
        int selEnd = Math.Max(_engine.CursorFlatIndex, _engine.SelectionFlatIndex);
        bool hasSel = _engine.HasSelection;

        float padding = 8;
        int numberCounter = 0;
        int lastBlockIndex = -1;

        for (int li = 0; li < _cachedLines.Count; li++)
        {
            var line = _cachedLines[li];
            var block = line.Block;
            if (block == null) continue;

            int bi = line.BlockIndex;
            if (bi != lastBlockIndex)
            {
                lastBlockIndex = bi;
                if (bi >= 0 && bi < _engine.Document.Blocks.Count)
                {
                    var b = _engine.Document.Blocks[bi];
                    if (b.Type == RichTextBlockType.NumberItem)
                        numberCounter++;
                    else if (b.Type != RichTextBlockType.BulletItem)
                        numberCounter = 0;
                }
            }

            float leftMargin = GetLeftMargin(line.Block!.Type) + line.Block.IndentLevel * 16f;
            float fontSize = GetBlockFontSize(line.Block.Type);

            // Compute alignment offset for the line
            float lineWidth = 0;
            foreach (var r in line.Runs)
                lineWidth = Math.Max(lineWidth, r.X + r.Width);
            float available = Width - padding * 2 - leftMargin;
            float alignOffset = 0;
            if (block.Alignment == BlockAlignment.Center)
                alignOffset = Math.Max(0, (available - lineWidth) / 2f);
            else if (block.Alignment == BlockAlignment.Right)
                alignOffset = Math.Max(0, available - lineWidth);
            // Justify not implemented

            RenderListMarker(g, line, li, bi, fontSize, padding, contentOffsetY);

            foreach (var run in line.Runs)
            {
                RenderRun(g, run, line, padding, leftMargin + alignOffset, zoom, hasSel, selStart, selEnd, cursorFlat, contentOffsetY);
            }

            if (!_cursorScreenValid && line.BlockIndex == _engine.CursorBlock && line.Runs.Count == 0)
            {
                _cursorScreenX = (int)(padding + GetLeftMargin(line.Block!.Type));
                _cursorScreenY = (int)line.Y + contentOffsetY;
                _cursorScreenValid = true;
            }
        }

        PositionEndOfDocumentCursor(padding, cursorFlat);

        DrawCursor(g);

        if (toolbarHeight > 0)
            RenderToolbarPopups(g, zoom, toolbarHeight);

        base.Render(g);
    }

    private void RenderListMarker(Graphics g, VisualLine line, int lineIndex, int blockIndex, float fontSize, float padding, int offsetY)
    {
        if (line.Block?.Type is not (RichTextBlockType.BulletItem or RichTextBlockType.NumberItem)) return;
        if (lineIndex > 0 && _cachedLines![lineIndex - 1].BlockIndex == blockIndex) return;

        float markerX = padding;
        if (line.Block.Type == RichTextBlockType.BulletItem)
        {
            float dotSize = fontSize * 0.4f;
            float dotY = line.Y + (fontSize * 0.4f) + offsetY;
            g.FillEllipse(ForeColor, markerX + 2, dotY, dotSize, dotSize);
        }
        else
        {
            // Count list numbers only when block changes — reuse the counter from Render loop
            int numberCounter = 0;
            for (int i = 0; i <= lineIndex; i++)
            {
                var b = _cachedLines![i].Block;
                if (b == null) continue;
                if (_cachedLines[i].BlockIndex != blockIndex)
                {
                    if (b.Type == RichTextBlockType.NumberItem)
                        numberCounter++;
                    else if (b.Type != RichTextBlockType.BulletItem)
                        numberCounter = 0;
                }
            }
            g.DrawString($"{numberCounter}.", new Font("Arial", fontSize, FontStyle.Regular), ForeColor, markerX, line.Y + offsetY);
        }
    }

    private void RenderRun(Graphics g, LayoutRun run, VisualLine line, float padding, float leftMargin, float zoom,
        bool hasSel, int selStart, int selEnd, int cursorFlat, int offsetY)
    {
        float runX = padding + leftMargin + run.X;
        float runY = line.Y + offsetY;
        var source = run.Source;

        if (run.Source is TextRun tr)
        {
            RenderTextRun(g, run, line, runX, runY, tr, zoom, hasSel, selStart, selEnd, offsetY);
        }
        else if (source is ImageRun)
        {
            g.FillRectangle(ThemeManager.CurrentTheme.TextBoxText, runX, runY, 32, 32);
        }

        RenderTableGrid(g, run, line, runX, runY);
    }

    private void RenderTextRun(Graphics g, LayoutRun run, VisualLine line, float runX, float runY, TextRun tr, float zoom,
        bool hasSel, int selStart, int selEnd, int offsetY)
    {
        var block = line.Block;

        var effectiveStyle = tr.Style;
        if (block?.Type is RichTextBlockType.Heading1 or RichTextBlockType.Heading2
            or RichTextBlockType.Heading3 or RichTextBlockType.Heading4
            or RichTextBlockType.Heading5 or RichTextBlockType.Heading6)
            effectiveStyle |= FontStyle.Bold;

        bool isLink = run.ContentIndex >= 0 && run.ContentIndex < block!.Content.Count
            && block.Content[run.ContentIndex] is HyperlinkRun;
        if (isLink) effectiveStyle |= FontStyle.Underline;

        // Use the run's own font family and size so toolbar changes (fontName/fontSize) are
        // actually rendered. The layout engine already measures with tr.FontFamily/tr.FontSize,
        // so this keeps rendering consistent with the reserved space. Falls back to the block
        // default size only when a run carries no explicit size.
        float renderFontSize = tr.FontSize > 0 ? tr.FontSize : GetBlockFontSize(line.Block!.Type);
        var font = new Font(tr.FontFamily, renderFontSize, effectiveStyle);
        var textColor = isLink ? Color.FromArgb(0, 0, 238)
            : (tr.ForeColor.Equals(Color.Empty) ? ForeColor : tr.ForeColor);
        var measured = Platform.Platform.MeasureText(run.DisplayText, font, zoom);
        float runHeight = (float)measured.height / zoom;

        if (!tr.BackColor.Equals(Color.Empty))
            g.FillRectangle(tr.BackColor, runX, runY, measured.width / zoom, runHeight);

        g.DrawString(run.DisplayText, font, textColor, runX, runY);

        if (hasSel) RenderSelection(g, run, line, runX, runY, font, zoom, selStart, selEnd);
        if (!_cursorScreenValid) PositionCursor(run, line, runX, runY, font, zoom);
    }

    private void RenderSelection(Graphics g, LayoutRun run, VisualLine line, float runX, float runY, Font font, float zoom,
        int selStart, int selEnd)
    {
        int runStartFlat = TextLayoutEngine.ToFlatIndex(_engine.Document, line.BlockIndex,
            run.ContentIndex, run.StartOffset, run.CellIndex);
        int runEndFlat = runStartFlat + Math.Max(run.Length, 1);

        if (selStart < runEndFlat && selEnd > runStartFlat)
        {
            int localSelStart = Math.Max(0, selStart - runStartFlat);
            int localSelEnd = Math.Min(run.Length, selEnd - runStartFlat);

            string beforeSel = run.DisplayText[..Math.Min(localSelStart, run.DisplayText.Length)];
            string selText = localSelEnd > localSelStart && localSelStart < run.DisplayText.Length
                ? run.DisplayText[localSelStart..Math.Min(localSelEnd, run.DisplayText.Length)]
                : "";
            float selBeforeWidth = Platform.Platform.MeasureText(beforeSel, font, zoom).width / zoom;
            float selTextWidth = Platform.Platform.MeasureText(selText, font, zoom).width / zoom;

            int selX = (int)(runX + selBeforeWidth);
            int selW = (int)Math.Max(selTextWidth, 2);
            g.FillRectangle(ThemeManager.CurrentTheme.Highlight, selX, runY, selW, run.Height);
            if (!string.IsNullOrEmpty(selText))
                g.DrawString(selText, font, ThemeManager.CurrentTheme.HighlightText, selX, runY);
        }
    }

    private void PositionCursor(LayoutRun run, VisualLine line, float runX, float runY, Font font, float zoom)
    {
        if (line.BlockIndex != _engine.CursorBlock) return;

        bool cursorMatch = false;
        int localOff = 0;

        if (run.CellIndex >= 0 && line.Block?.Type == RichTextBlockType.Table &&
            line.Block.Rows != null && run.CellIndex == _engine.CursorCell)
        {
            int totalCols = line.Block.ColCount;
            int totalRows = line.Block.Rows.Count;
            int targetRow = run.CellIndex / totalCols;
            int targetCol = run.CellIndex % totalCols;
            if (targetRow < totalRows && targetCol < line.Block.Rows[targetRow].Cells.Count)
            {
                var targetCell = line.Block.Rows[targetRow].Cells[targetCol];
                int totalCellLen = targetCell.Content.Sum(c => c.Length);
                if (_engine.CursorOffset >= 0 && _engine.CursorOffset <= totalCellLen)
                {
                    cursorMatch = true;
                    localOff = _engine.CursorOffset;
                }
            }
        }
        else if (run.CellIndex < 0 && run.ContentIndex == _engine.CursorContent &&
            run.StartOffset <= _engine.CursorOffset &&
            _engine.CursorOffset <= run.StartOffset + run.Length)
        {
            cursorMatch = true;
            localOff = _engine.CursorOffset - run.StartOffset;
        }

        if (cursorMatch)
        {
            string beforeCursor = run.DisplayText[..Math.Min(localOff, run.DisplayText.Length)];
            float measuredWidth = Platform.Platform.MeasureText(beforeCursor, font, zoom).width;
            _cursorScreenX = (int)(runX + measuredWidth / zoom);
            _cursorScreenY = (int)runY;
            _cursorScreenValid = true;
        }
    }

    private void RenderTableGrid(Graphics g, LayoutRun run, VisualLine line, float runX, float runY)
    {
        if (run.CellIndex < 0 || line.Block?.Type != RichTextBlockType.Table || line.Block?.Rows == null) return;

        float cellLeft = runX - TextLayoutEngine.CellPadding;
        float cellTop = runY;
        float cellRight = cellLeft + run.Width;
        float cellBottom = runY + run.Height;
        int totalCols = line.Block!.ColCount;
        int totalRows = line.Block.Rows.Count;
        int colIdx = run.CellIndex % totalCols;
        int rowIdx = run.CellIndex / totalCols;

        g.DrawLine(Color.Gray, cellLeft, cellTop, cellLeft, cellBottom, 1);
        g.DrawLine(Color.Gray, cellLeft, cellTop, cellRight, cellTop, 1);
        if (colIdx == totalCols - 1)
            g.DrawLine(Color.Gray, cellRight, cellTop, cellRight, cellBottom, 1);
        if (rowIdx == totalRows - 1)
            g.DrawLine(Color.Gray, cellLeft, cellBottom, cellRight, cellBottom, 1);
    }

   private void PositionEndOfDocumentCursor(float padding, int cursorFlat)
    {
        if (!_cursorScreenValid && _cachedLines != null && _cachedLines.Count > 0)
        {
            int totalLen = _engine.Document.TotalLength;
            if (cursorFlat >= totalLen && totalLen > 0)
            {
                var lastLine = _cachedLines[^1];
                if (lastLine.Runs.Count > 0)
                {
                    var last = lastLine.Runs[^1];
                    float lx = padding + GetLeftMargin(lastLine.Block?.Type ?? 0) + last.X + last.Width;
                    _cursorScreenX = (int)lx;
                    _cursorScreenY = (int)lastLine.Y;
                    _cursorScreenValid = true;
                }
            }
        }
    }

    private void InvalidateLayout()
    {
        _layoutDirty = true;
        _preferredX = -1;
    }

    private void EnsureLayout(float availableWidth, float zoom)
    {
        if (!_layoutDirty && _cachedLines != null &&
            Math.Abs(_cachedAvailableWidth - availableWidth) < 0.5f &&
            Math.Abs(_cachedZoom - zoom) < 0.01f)
            return;

        _cachedLines = TextLayoutEngine.Layout(
            _engine.Document, Math.Max(availableWidth - 8, 50), zoom,
            out _documentWidth, out _documentHeight);
        _cachedAvailableWidth = availableWidth;
        _cachedZoom = zoom;
        _layoutDirty = false;
    }

    private void DrawCursor(Graphics g)
    {
        if (!Focused || _readOnly) return;

        bool visible = (Environment.TickCount % (CursorBlinkInterval * 2)) < CursorBlinkInterval;
        if (!visible) return;
        if (!_cursorScreenValid)
        {
            _cursorScreenX = 4;
            _cursorScreenY = 4;
        }

        int cy = _cursorScreenY;
        if (cy < 0 || cy >= Height) return;
        if (cy + 16 > Height) cy = Height - 16;

        g.DrawLine(ForeColor, _cursorScreenX, cy, _cursorScreenX, cy + 14, 1);
    }

    /// <inheritdoc/>
    protected internal override void OnMouseDown(EventArgs e)
    {
        if (e is MouseEventArgs mouseArgs)
        {
            float zoom = EffectiveZoom;
            int toolbarHeight = ShowToolbar ? (int)(28 * zoom) : 0;
            if (ShowToolbar && mouseArgs.Y < toolbarHeight)
            {
                HandleToolbarMouseDown(mouseArgs.X, mouseArgs.Y, zoom, toolbarHeight);
                Invalidate();
                return;
            }

            // Click on (or outside) an open toolbar popup
            if (ShowToolbar && (_toolbarColorPickerOpen || _toolbarFontPopupOpen || _toolbarSizePopupOpen))
            {
                bool popupConsumed = HandleToolbarPopupMouseDown(mouseArgs.X, mouseArgs.Y, zoom, toolbarHeight);
                Invalidate();
                if (popupConsumed)
                    return;
            }

            EnsureLayout(Width, zoom);

            int contentY = mouseArgs.Y - toolbarHeight;
            if (contentY < 0) contentY = 0;

            if (_cachedLines != null && _cachedLines.Count > 0)
            {
              var pos = TextLayoutEngine.HitTest(
                    _engine.Document, _cachedLines,
                    mouseArgs.X, contentY, zoom,
                    out var hitRun, 8);

                _engine.CursorBlock = pos.BlockIndex;
                _engine.CursorOffset = pos.CharOffset;
                _engine.SelectionBlock = _engine.CursorBlock;
                _engine.SelectionOffset = _engine.CursorOffset;

                // Table cell click: set CursorCell and CursorContent from hit run
                if (hitRun != null && hitRun.CellIndex >= 0)
                {
                    _engine.CursorCell = hitRun.CellIndex;
                    _engine.SelectionCell = hitRun.CellIndex;
                    _engine.CursorContent = 0;
                    _engine.SelectionContent = 0;
                }
                else
                {
                    _engine.CursorCell = -1;
                    _engine.SelectionCell = -1;
                    _engine.CursorContent = pos.ContentIndex;
                    _engine.SelectionContent = pos.ContentIndex;
                }

                // Double-click word selection
                if (mouseArgs.Clicks >= 2 && hitRun != null && hitRun.Source is TextRun tr)
                {
                    string text = hitRun.DisplayText;
                    int localOffset = pos.CharOffset - hitRun.StartOffset;
                    if (localOffset < 0) localOffset = 0;
                    if (localOffset > text.Length) localOffset = text.Length;

                    int start = localOffset;
                    while (start > 0 && char.IsLetterOrDigit(text[start - 1])) start--;
                    int end = localOffset;
                    while (end < text.Length && char.IsLetterOrDigit(text[end])) end++;

                    _engine.SelectionBlock = pos.BlockIndex;
                    _engine.SelectionContent = pos.ContentIndex;
                    _engine.SelectionOffset = hitRun.StartOffset + start;
                    _engine.CursorBlock = pos.BlockIndex;
                    _engine.CursorContent = pos.ContentIndex;
                    _engine.CursorOffset = hitRun.StartOffset + end;

                    if (hitRun.CellIndex >= 0)
                    {
                        _engine.SelectionCell = hitRun.CellIndex;
                        _engine.CursorCell = hitRun.CellIndex;
                    }
                }

                _preferredX = -1;

                _lastWasLink = hitRun != null && hitRun.ContentIndex >= 0 && hitRun.ContentIndex < _engine.Document.Blocks[pos.BlockIndex].Content.Count
                    && _engine.Document.Blocks[pos.BlockIndex].Content[hitRun.ContentIndex] is HyperlinkRun;
            }

            UpdateLinkCursor();

            CapturingMouse = true;
            Invalidate();
            
        }

        base.OnMouseDown(e);
        Focused = true;
    }

    /// <inheritdoc/>
    protected internal override void OnMouseMove(EventArgs e)
    {
        if (e is MouseEventArgs mouseArgs)
        {
            float zoom = EffectiveZoom;
            int toolbarHeight = ShowToolbar ? (int)(28 * zoom) : 0;
            if (ShowToolbar && mouseArgs.Y < toolbarHeight)
            {
                int hover = -1;
                for (int i = 0; i < ToolbarButtonCount; i++)
                {
                    var r = GetToolbarButtonRect(i, zoom, toolbarHeight);
                    if (mouseArgs.X >= r.X && mouseArgs.X <= r.Right && mouseArgs.Y >= r.Y && mouseArgs.Y <= r.Bottom)
                    {
                        hover = i;
                        break;
                    }
                }
                if (_toolbarHoverButton != hover)
                {
                    _toolbarHoverButton = hover;
                    Invalidate();
                }
                return;
            }

            // Pointer is below the toolbar: clear any stale button hover highlight
            if (ShowToolbar && _toolbarHoverButton != -1)
            {
                _toolbarHoverButton = -1;
                Invalidate();
            }

            // Hover feedback for an open toolbar popup (rendered above the content)
            if (ShowToolbar && (_toolbarColorPickerOpen || _toolbarFontPopupOpen || _toolbarSizePopupOpen))
            {
                int popupHover = HitTestToolbarPopup(mouseArgs.X, mouseArgs.Y, zoom, toolbarHeight);
                if (_toolbarPopupHover != popupHover)
                {
                    _toolbarPopupHover = popupHover;
                    Invalidate();
                }
                if (popupHover >= 0)
                    return;
            }
            if (_cachedLines != null)
            {
                EnsureLayout(Width, zoom);
                int contentY = mouseArgs.Y - toolbarHeight;
                if (contentY < 0) contentY = 0;
                if (_cachedLines.Count > 0)
            {
                var pos = TextLayoutEngine.HitTest(
                    _engine.Document, _cachedLines,
                    mouseArgs.X, contentY, zoom,
                    out var hitRun, 8);

                if (IsPressed)
                {
                    _engine.CursorBlock = pos.BlockIndex;
                    _engine.CursorOffset = pos.CharOffset;

                    // Table cell drag selection
                    if (hitRun != null && hitRun.CellIndex >= 0)
                    {
                        _engine.CursorCell = hitRun.CellIndex;
                        _engine.CursorContent = 0;
                    }
                    else
                    {
                        _engine.CursorCell = -1;
                        _engine.CursorContent = pos.ContentIndex;
                    }

                    Invalidate();
                }

                _lastWasLink = hitRun != null && hitRun.ContentIndex >= 0 && hitRun.ContentIndex < _engine.Document.Blocks[pos.BlockIndex].Content.Count
                    && _engine.Document.Blocks[pos.BlockIndex].Content[hitRun.ContentIndex] is HyperlinkRun;

                UpdateLinkCursor();
            }
        }
    }

        base.OnMouseMove(e);
    }

     /// <inheritdoc/>
    protected internal override void OnMouseUp(EventArgs e)
    {
        CapturingMouse = false;

        if (e is MouseEventArgs mouseArgs && _cachedLines != null)
        {
            float zoom = EffectiveZoom;
            int toolbarHeight = ShowToolbar ? (int)(28 * zoom) : 0;
            EnsureLayout(Width, zoom);
            int contentY = mouseArgs.Y - toolbarHeight;
            if (contentY < 0) contentY = 0;

            if (_cachedLines != null && _cachedLines.Count > 0)
            {
                var pos = TextLayoutEngine.HitTest(
                    _engine.Document, _cachedLines,
                    mouseArgs.X, contentY, zoom,
                    out var hitRun, 8);

                if (hitRun != null && hitRun.ContentIndex >= 0 && hitRun.ContentIndex < _engine.Document.Blocks[pos.BlockIndex].Content.Count
                    && _engine.Document.Blocks[pos.BlockIndex].Content[hitRun.ContentIndex] is HyperlinkRun linkRun
                    && mouseArgs.Button == MouseButtons.Left)
                {
                    bool ctrlOrOpen = _ctrlPressed || LinkBehavior == LinkBehavior.OpenInBrowser;
                    if (ctrlOrOpen)
                    {
                        OnLinkClick(linkRun.Url, linkRun);
                    }
                }
            }
        }

        Invalidate();
        

        base.OnMouseUp(e);
    }

    /// <summary>
    /// Raises the MouseWheel event. When the font family popup is open and the cursor is
    /// over it, the wheel scrolls the list so long lists of installed fonts stay navigable.
    /// </summary>
    /// <param name="e">A <see cref="MouseEventArgs"/> that contains the event data.</param>
    protected internal override void OnMouseWheel(EventArgs e)
    {
        if (ShowToolbar && _toolbarFontPopupOpen && e is MouseEventArgs me)
        {
            float zoom = EffectiveZoom;
            int toolbarHeight = (int)(28 * zoom);
            var rect = GetToolbarPopupRect(ToolbarPopupKind.ToolbarPopupFont, zoom, toolbarHeight);
            if (me.X >= rect.X && me.X <= rect.Right && me.Y >= rect.Y && me.Y <= rect.Bottom)
            {
                int steps = (int)Math.Round(me.Delta);
                if (steps != 0)
                {
                    // Same sign convention as ScrollBarEngine.HandleMouseWheel: a positive
                    // delta scrolls up (towards earlier entries). Scroll offset is kept in
                    // base (unscaled) units and converted to pixels at render/hit-test time.
                    int fullH = ToolbarPopupPadding * 2 + ToolbarFontNames.Length * ToolbarPopupItemHeight;
                    int visibleH = (int)(rect.Height / zoom);
                    int maxScroll = Math.Max(0, fullH - visibleH);
                    _toolbarFontPopupScroll = Math.Clamp(
                        _toolbarFontPopupScroll - steps * ToolbarPopupItemHeight * 3, 0, maxScroll);
                    Invalidate();
                }
            }
        }

        base.OnMouseWheel(e);
    }

    /// <inheritdoc/>
    protected internal override void OnKeyDown(KeyEventArgs e)
    {
        if (_readOnly) { base.OnKeyDown(e); return; }

        _ctrlPressed = e.Modifiers.HasFlag(ModifierKeys.Control);
        bool shift = e.Modifiers.HasFlag(ModifierKeys.Shift);
        bool ctrl = e.Modifiers.HasFlag(ModifierKeys.Control);

        bool handled = false;

        if (ctrl) handled = HandleCtrlShortcut(e.KeyCode);
        if (!handled) handled = HandleCharacterNavigation(e.KeyCode, shift);
        if (!handled) handled = HandleVisualNavigation(e.KeyCode, shift);
        if (!handled && e.KeyCode == Keys.Tab) handled = HandleTableTab(shift);

        if (!handled)
        {
            switch (e.KeyCode)
            {
                case Keys.Back: _engine.HandleBackspace(); handled = true; break;
                case Keys.Delete: _engine.HandleDelete(); handled = true; break;
                case Keys.Enter:
                    if (shift) _engine.InsertLineBreak();
                    else _engine.HandleEnter();
                    handled = true;
                    break;
            }
        }

        if (handled)
        {
            e.Handled = true;
            if (e.KeyCode is Keys.Back or Keys.Delete or Keys.Enter)
            {
                InvalidateLayout();
                ContentChanged?.Invoke(this, EventArgs.Empty);
            }
            Invalidate();
            
            base.OnKeyDown(e);
        }
        else
        {
            base.OnKeyDown(e);
        }
    }

    private bool HandleCtrlShortcut(Keys keyCode)
    {
        switch (keyCode)
        {
            case Keys.B: ApplyFormat("bold"); return true;
            case Keys.I: ApplyFormat("italic"); return true;
            case Keys.U: ApplyFormat("underline"); return true;
            case Keys.S: ApplyFormat("strikethrough"); return true;
            case Keys.Home: GoToDocumentBoundary(true); return true;
            case Keys.End: GoToDocumentBoundary(false); return true;
        }
        return false;
    }

    private bool HandleCharacterNavigation(Keys keyCode, bool shift)
    {
        if (keyCode != Keys.Left && keyCode != Keys.Right) return false;
        if (shift && !_engine.HasSelection) ResetSelection();
        if (keyCode == Keys.Left) _engine.MoveLeft(); else _engine.MoveRight();
        if (!shift) ResetSelection();
        return true;
    }

    private bool HandleVisualNavigation(Keys keyCode, bool shift)
    {
        if (keyCode is not (Keys.Up or Keys.Down or Keys.Home or Keys.End)) return false;
        if (shift && !_engine.HasSelection) ResetSelection();
        if (keyCode is Keys.Up) MoveVisualLine(-1);
        else if (keyCode is Keys.Down) MoveVisualLine(1);
        else MoveToVisualLineBoundary(keyCode == Keys.Home);
        if (!shift) ResetSelection();
        return true;
    }

    private bool HandleTableTab(bool shift)
    {
        var blk = _engine.CursorBlock >= 0 && _engine.CursorBlock < _engine.Document.Blocks.Count
            ? _engine.Document.Blocks[_engine.CursorBlock] : null;
        if (blk?.Type == RichTextBlockType.Table && blk.Rows != null && _engine.CursorCell >= 0)
        {
            int totalCells = blk.Rows.Count * blk.ColCount;
            if (shift)
            {
                _engine.CursorCell = _engine.CursorCell > 0 ? _engine.CursorCell - 1 : 0;
            }
            else
            {
                if (_engine.CursorCell + 1 >= totalCells)
                {
                    _engine.AddRow();
                    InvalidateLayout();
                }
                else
                {
                    _engine.CursorCell++;
                }
            }
            _engine.CursorContent = 0;
            _engine.CursorOffset = 0;
            _engine.SelectionBlock = _engine.CursorBlock;
            _engine.SelectionContent = 0;
            _engine.SelectionOffset = 0;
            _engine.SelectionCell = _engine.CursorCell;
            return true;
        }
        return false;
    }

    private void GoToDocumentBoundary(bool atStart)
    {
        if (atStart)
        {
            _engine.CursorBlock = 0;
            _engine.CursorContent = 0;
            _engine.CursorOffset = 0;
        }
        else
        {
            int lastB = _engine.Document.Blocks.Count - 1;
            if (lastB >= 0)
            {
                var blk = _engine.Document.Blocks[lastB];
                int lastC = blk.Content.Count - 1;
                int lastOff = lastC >= 0 && blk.Content[lastC] is TextRun tr ? tr.Length : 0;
                _engine.CursorBlock = lastB;
                _engine.CursorContent = Math.Max(0, lastC);
                _engine.CursorOffset = lastOff;
            }
        }
        _engine.SelectionBlock = _engine.CursorBlock;
        _engine.SelectionContent = _engine.CursorContent;
        _engine.SelectionOffset = _engine.CursorOffset;
        _engine.CursorCell = -1;
        _engine.SelectionCell = -1;
    }

    private void ResetSelection()
    {
        _engine.SelectionBlock = _engine.CursorBlock;
        _engine.SelectionContent = _engine.CursorContent;
        _engine.SelectionOffset = _engine.CursorOffset;
        _engine.SelectionCell = _engine.CursorCell;
    }

    /// <inheritdoc/>
    protected internal override void OnKeyUp(KeyEventArgs e)
    {
        if (_readOnly) { base.OnKeyUp(e); return; }
        _ctrlPressed = e.Modifiers.HasFlag(ModifierKeys.Control);
        base.OnKeyUp(e);
    }

    /// <summary>Handles text input from keyboard.</summary>
    protected internal override void OnTextInput(string text)
    {
        if (_readOnly || string.IsNullOrEmpty(text)) { base.OnTextInput(text); return; }
        _engine.InsertText(text);
        InvalidateLayout();
        Invalidate();
        ContentChanged?.Invoke(this, EventArgs.Empty);
    }

    private void MoveVisualLineUp() => MoveVisualLine(-1);
    private void MoveVisualLineDown() => MoveVisualLine(1);

    private void MoveVisualLine(int direction)
    {
        EnsureLayout(Width, EffectiveZoom);
        if (_cachedLines == null || _cachedLines.Count == 0)
        {
            if (direction < 0) _engine.MoveUp(); else _engine.MoveDown();
            return;
        }

        // Table cell: move to same column in previous/next row
        var block = _engine.Document.Blocks.Count > 0 && _engine.CursorBlock >= 0 &&
            _engine.CursorBlock < _engine.Document.Blocks.Count
            ? _engine.Document.Blocks[_engine.CursorBlock] : null;
        if (block?.Type == RichTextBlockType.Table && block.Rows != null && _engine.CursorCell >= 0)
        {
            if (direction < 0)
            {
                if (_engine.CursorCell >= block.ColCount)
                {
                    _engine.CursorCell -= block.ColCount;
                    _engine.CursorContent = 0;
                    _engine.CursorOffset = 0;
                }
            }
            else
            {
                int nextRowStart = _engine.CursorCell + block.ColCount;
                int totalCells = block.Rows.Count * block.ColCount;
                if (nextRowStart < totalCells)
                {
                    _engine.CursorCell = nextRowStart;
                    _engine.CursorContent = 0;
                    _engine.CursorOffset = 0;
                }
            }
            Invalidate();
            return;
        }

        _preferredX = _cursorScreenX;
        int cursorFlat = _engine.CursorFlatIndex;

        int currentLineIndex = FindCurrentRunIndex();
        if (currentLineIndex < 0) { if (direction < 0) _engine.MoveUp(); else _engine.MoveDown(); return; }

        VisualLine? targetLine = FindTargetLine(currentLineIndex, direction);
        if (targetLine != null)
        {
            var pos = FindPositionAtXInLine(targetLine, _preferredX, EffectiveZoom);
            _engine.CursorBlock = pos.BlockIndex;
            _engine.CursorContent = pos.ContentIndex;
            _engine.CursorOffset = pos.CharOffset;

            // Set CursorCell when entering/within a table block
            if (targetLine.Block?.Type == RichTextBlockType.Table && targetLine.Block.Rows != null)
            {
                float padding = 8;
                float leftMargin = GetLeftMargin(targetLine.Block.Type);
                float contentX = _preferredX - padding - leftMargin;
                _engine.CursorCell = -1;
                foreach (var run in targetLine.Runs)
                {
                    if (contentX >= run.X && contentX <= run.X + run.Width)
                    {
                        _engine.CursorCell = run.CellIndex;
                        break;
                    }
                }
                if (_engine.CursorCell < 0 && targetLine.Runs.Count > 0)
                    _engine.CursorCell = targetLine.Runs[0].CellIndex;
            }
            else
            {
                _engine.CursorCell = -1;
            }
        }
        else
        {
            if (direction < 0) _engine.MoveUp(); else _engine.MoveDown();
        }
    }

    private int FindCurrentRunIndex()
    {
        int cursorFlat = _engine.CursorFlatIndex;
        for (int li = 0; li < _cachedLines!.Count; li++)
        {
            var line = _cachedLines[li];
            if (line.BlockIndex != _engine.CursorBlock) continue;

            bool found = false;
            foreach (var run in line.Runs)
            {
                int runStart = TextLayoutEngine.ToFlatIndex(_engine.Document,
                    line.BlockIndex, run.ContentIndex, run.StartOffset, run.CellIndex);
                int runEnd = runStart + run.Length;
                if (cursorFlat >= runStart && cursorFlat <= runEnd)
                {
                    found = true;
                    break;
                }
            }

            if (found || (line.BlockIndex == _engine.CursorBlock && line.Runs.Count == 0))
                return li;
        }
        return -1;
    }

    private VisualLine? FindTargetLine(int currentIndex, int direction)
    {
        if (direction < 0)
        {
            if (currentIndex > 0 && _cachedLines![currentIndex - 1].BlockIndex == _engine.CursorBlock)
                return _cachedLines[currentIndex - 1];
            for (int nl = currentIndex - 1; nl >= 0; nl--)
            {
                if (_cachedLines[nl].BlockIndex != _engine.CursorBlock)
                    return _cachedLines[nl];
            }
        }
        else
        {
            if (currentIndex + 1 < _cachedLines!.Count && _cachedLines[currentIndex + 1].BlockIndex == _engine.CursorBlock)
                return _cachedLines[currentIndex + 1];
            for (int nl = currentIndex + 1; nl < _cachedLines.Count; nl++)
            {
                if (_cachedLines[nl].BlockIndex != _engine.CursorBlock)
                    return _cachedLines[nl];
            }
        }
        return null;
    }

    private DocumentPosition FindPositionAtXInLine(VisualLine line, int prefX, float zoom)
    {
        float padding = 8;
        float leftMargin = GetLeftMargin(line.Block?.Type ?? 0);
        float lineStartX = padding + leftMargin;

        foreach (var run in line.Runs)
        {
            float runX = lineStartX + run.X;

            if (run.Source is TextRun tr)
            {
                string text = run.DisplayText;
                if (string.IsNullOrEmpty(text))
                {
                    if (prefX <= runX)
                        return new DocumentPosition(line.BlockIndex, run.ContentIndex, run.StartOffset);
                    continue;
                }

                var measFont = new Font(tr.FontFamily, tr.FontSize, tr.Style);

                if (prefX <= runX)
                {
                    return new DocumentPosition(line.BlockIndex, run.ContentIndex, run.StartOffset);
                }

                for (int i = 1; i <= text.Length; i++)
                {
                    string sub = text[..i];
                    float measured = Platform.Platform.MeasureText(sub, measFont, zoom).width / zoom;
                    float charX = runX + measured;

                    if (charX >= prefX)
                    {
                        return new DocumentPosition(line.BlockIndex, run.ContentIndex, run.StartOffset + i);
                    }
                }
            }
            else
            {
                if (prefX <= runX)
                    return new DocumentPosition(line.BlockIndex, run.ContentIndex, run.StartOffset);

                float runEndX = runX + run.Width;
                if (prefX <= runEndX)
                    return new DocumentPosition(line.BlockIndex, run.ContentIndex, run.StartOffset + Math.Min(1, run.Length));
            }
        }

        if (line.Runs.Count > 0)
        {
            var lastRun = line.Runs[^1];
            if (lastRun.Source is TextRun)
            {
                return new DocumentPosition(line.BlockIndex, lastRun.ContentIndex,
                    lastRun.StartOffset + lastRun.Length);
            }
            return new DocumentPosition(line.BlockIndex, lastRun.ContentIndex,
                lastRun.StartOffset + Math.Min(1, lastRun.Length));
        }

        return new DocumentPosition(line.BlockIndex, 0, 0);
    }

    private void MoveToVisualLineStart() => MoveToVisualLineBoundary(true);
    private void MoveToVisualLineEnd() => MoveToVisualLineBoundary(false);

    private void MoveToVisualLineBoundary(bool atStart)
    {
        EnsureLayout(Width, EffectiveZoom);
        if (_cachedLines == null || _cachedLines.Count == 0) return;

        int cursorFlat = _engine.CursorFlatIndex;

        foreach (var line in _cachedLines)
        {
            if (line.BlockIndex != _engine.CursorBlock) continue;
            foreach (var run in line.Runs)
            {
                int runStart = TextLayoutEngine.ToFlatIndex(_engine.Document,
                    line.BlockIndex, run.ContentIndex, run.StartOffset, run.CellIndex);
                int runEnd = runStart + run.Length;
                if (cursorFlat >= runStart && cursorFlat <= runEnd)
                {
                    var targetRun = atStart ? line.Runs[0] : line.Runs[^1];
                    _engine.CursorBlock = line.BlockIndex;
                    _engine.CursorContent = targetRun.ContentIndex;
                    _engine.CursorOffset = atStart ? targetRun.StartOffset : targetRun.StartOffset + targetRun.Length;
                    _engine.CursorCell = targetRun.CellIndex >= 0 ? targetRun.CellIndex : -1;
                    return;
                }
            }
            if (line.BlockIndex == _engine.CursorBlock && line.Runs.Count == 0)
            {
                _engine.CursorContent = 0;
                _engine.CursorOffset = 0;
                return;
            }
        }
        // No matching line found — fallback: go to block start
        _engine.CursorContent = 0;
        _engine.CursorOffset = 0;
    }

    private static float GetLeftMargin(RichTextBlockType type) =>
        type is RichTextBlockType.BulletItem or RichTextBlockType.NumberItem ? 30 : 0;

    /// <summary>
    /// Updates the cursor to a hand cursor when Ctrl is held and the mouse is over a hyperlink.
    /// </summary>
    private void UpdateLinkCursor()
    {
        if (_lastWasLink)
        {
            FindForm()?.Cursor = SystemCursorType.Hand;
        }
        else
        {
            FindForm()?.Cursor = null;
        }
    }

    private static float GetBlockFontSize(RichTextBlockType type) => type switch
    {
        RichTextBlockType.Heading1 => 24,
        RichTextBlockType.Heading2 => 20,
        RichTextBlockType.Heading3 => 18,
        RichTextBlockType.Heading4 => 16,
        RichTextBlockType.Heading5 => 14,
        RichTextBlockType.Heading6 => 12,
        _ => 12
    };

    /// <summary>
    /// Raises the <see cref="LinkClick"/> event and optionally opens the URL in the default application.
    /// </summary>
    /// <param name="url">The URL of the clicked hyperlink.</param>
    /// <param name="link">The <see cref="HyperlinkRun"/> that was clicked, or null.</param>
    protected virtual void OnLinkClick(string url, HyperlinkRun? link)
    {
        var args = new HtmlLinkEventArgs(url, link);
        LinkClick?.Invoke(this, args);

        if (!args.Handled && LinkBehavior == LinkBehavior.OpenInBrowser)
        {
            OpenUrl(url);
        }
    }

    /// <summary>
    /// Opens the specified URL in the default application (e.g. web browser).
    /// Works cross-platform on Linux, Windows, and macOS.
    /// </summary>
    /// <param name="url">The URL to open.</param>
    private static void OpenUrl(string url)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true
            });
        }
        catch
        {
        }
    }

    /// <summary>
    /// Handles mouse down events within the toolbar area.
    /// </summary>
    /// <param name="x">Mouse X coordinate.</param>
    /// <param name="y">Mouse Y coordinate.</param>
    /// <param name="zoom">Current zoom factor.</param>
    /// <param name="height">Toolbar height.</param>
    private void HandleToolbarMouseDown(int x, int y, float zoom, int height)
    {
        for (int i = 0; i < ToolbarButtonCount; i++)
        {
            var r = GetToolbarButtonRect(i, zoom, height);
            if (x >= r.X && x <= r.Right && y >= r.Y && y <= r.Bottom)
            {
                if (i < 11)
                {
                    _toolbarColorPickerOpen = false;
                    _toolbarFontPopupOpen = false;
                    _toolbarSizePopupOpen = false;
                    _toolbarPopupHover = -1;
                }
                HandleToolbarButton(i, zoom);
                return;
            }
        }
        HandleToolbarPopupMouseDown(x, y, zoom, height);
    }

    /// <summary>
    /// Handles mouse clicks inside an open toolbar popup (color, font or size).
    /// </summary>
    /// <param name="x">Mouse X coordinate.</param>
    /// <param name="y">Mouse Y coordinate.</param>
    /// <param name="zoom">Current zoom factor.</param>
    /// <param name="height">Toolbar height.</param>
    /// <returns><c>true</c> when the click was consumed by an open popup; <c>false</c> when no popup was open or the click landed outside all popups (open popups are then closed).</returns>
    private bool HandleToolbarPopupMouseDown(int x, int y, float zoom, int height)
    {
        int pad = (int)(ToolbarPopupPadding * zoom);
        if (_toolbarColorPickerOpen)
        {
            var popupRect = GetToolbarPopupRect(ToolbarPopupKind.ToolbarPopupColor, zoom, height);
            if (x >= popupRect.X && x <= popupRect.Right && y >= popupRect.Y && y <= popupRect.Bottom)
            {
                int cell = (int)(ToolbarColorCellSize * zoom);
                int col = (x - popupRect.X - pad) / cell;
                int row = (y - popupRect.Y - pad) / cell;
                int colIndex = row * ToolbarColorColumns + col;
                if (col >= 0 && col < ToolbarColorColumns && row >= 0 && colIndex < ToolbarColors.Length)
                {
                    _toolbarColorPickerIndex = colIndex;
                    _toolbarColorPickerOpen = false;
                    ApplyFormat("foreColor", GetToolbarColor(colIndex));
                }
                return true;
            }
        }
        else if (_toolbarFontPopupOpen)
        {
            var popupRect = GetToolbarPopupRect(ToolbarPopupKind.ToolbarPopupFont, zoom, height);
            if (x >= popupRect.X && x <= popupRect.Right && y >= popupRect.Y && y <= popupRect.Bottom)
            {
                int itemH = (int)(ToolbarPopupItemHeight * zoom);
                int scroll = (int)(_toolbarFontPopupScroll * zoom);
                int idx = (y - popupRect.Y - pad + scroll) / itemH;
                if (idx >= 0 && idx < ToolbarFontNames.Length)
                    ApplyFormat("fontName", ToolbarFontNames[idx]);
                _toolbarFontPopupOpen = false;
                return true;
            }
        }
        else if (_toolbarSizePopupOpen)
        {
            var popupRect = GetToolbarPopupRect(ToolbarPopupKind.ToolbarPopupSize, zoom, height);
            if (x >= popupRect.X && x <= popupRect.Right && y >= popupRect.Y && y <= popupRect.Bottom)
            {
                int itemW = (int)(ToolbarSizeItemWidth * zoom);
                int itemH = (int)(ToolbarPopupItemHeight * zoom);
                int col = (x - popupRect.X - pad) / itemW;
                int row = (y - popupRect.Y - pad) / itemH;
                int idx = row * ToolbarSizeColumns + col;
                if (col >= 0 && col < ToolbarSizeColumns && row >= 0 && idx < ToolbarFontSizes.Length)
                    ApplyFormat("fontSize", ToolbarFontSizes[idx]);
                _toolbarSizePopupOpen = false;
                return true;
            }
        }

        // Click outside an open popup closes all popups
        _toolbarColorPickerOpen = false;
        _toolbarFontPopupOpen = false;
        _toolbarSizePopupOpen = false;
        _toolbarPopupHover = -1;
        return false;
    }

    /// <summary>
    /// Returns the hex color string for the toolbar color picker index.
    /// </summary>
    /// <param name="index">Color index.</param>
    /// <returns>Hex color string.</returns>
    private string GetToolbarColor(int index)
    {
        var c = ToolbarColors[index];
        return $"#{c.R:X2}{c.G:X2}{c.B:X2}";
    }

    /// <summary>
    /// Returns the rendered width of the toolbar item with the given id at the specified zoom.
    /// </summary>
    /// <param name="id">Toolbar button identifier.</param>
    /// <param name="zoom">Current zoom factor.</param>
    /// <returns>Item width in pixels.</returns>
    private static int ToolbarItemWidth(int id, float zoom)
    {
        int baseWidth = id switch
        {
            12 => 110,   // font family dropdown
            13 => 56,    // font size dropdown
            _ => 22      // icon buttons
        };
        return (int)(baseWidth * zoom);
    }

    /// <summary>
    /// Returns the gap (in pixels) that follows the toolbar item with the given id.
    /// Group separators (after strikethrough, outdent, right-align and color) get a wider gap.
    /// </summary>
    /// <param name="id">Toolbar button identifier.</param>
    /// <param name="zoom">Current zoom factor.</param>
    /// <returns>Gap width in pixels.</returns>
    private static int ToolbarGapAfter(int id, float zoom)
    {
        int baseGap = id is 3 or 7 or 10 or 11 ? 8 : 2;
        return (int)(baseGap * zoom);
    }

    /// <summary>
    /// Returns the x-coordinate of the left edge of the toolbar item with the given id.
    /// </summary>
    /// <param name="id">Toolbar button identifier.</param>
    /// <param name="zoom">Current zoom factor.</param>
    /// <returns>X coordinate in pixels.</returns>
    private int GetToolbarButtonX(int id, float zoom)
    {
        int x = (int)(4 * zoom);
        for (int i = 0; i < id; i++)
            x += ToolbarItemWidth(i, zoom) + ToolbarGapAfter(i, zoom);
        return x;
    }

    /// <summary>
    /// Returns the bounding rectangle of the toolbar item with the given id.
    /// </summary>
    /// <param name="id">Toolbar button identifier.</param>
    /// <param name="zoom">Current zoom factor.</param>
    /// <param name="height">Toolbar height.</param>
    /// <returns>The item rectangle.</returns>
    private Rectangle GetToolbarButtonRect(int id, float zoom, int height)
    {
        int btnSize = (int)(22 * zoom);
        int y = (height - btnSize) / 2;
        return new Rectangle(GetToolbarButtonX(id, zoom), y, ToolbarItemWidth(id, zoom), btnSize);
    }

    /// <summary>
    /// Returns the bounding rectangle of the specified toolbar popup, positioned below its trigger button
    /// and clamped so it stays within the control horizontally.
    /// </summary>
    /// <param name="kind">The popup to measure.</param>
    /// <param name="zoom">Current zoom factor.</param>
    /// <param name="height">Toolbar height (the popup's top edge).</param>
    /// <returns>The popup rectangle.</returns>
    private Rectangle GetToolbarPopupRect(ToolbarPopupKind kind, float zoom, int height)
    {
        int triggerId = kind switch
        {
            ToolbarPopupKind.ToolbarPopupColor => 11,
            ToolbarPopupKind.ToolbarPopupFont => 12,
            _ => 13
        };
        var triggerRect = GetToolbarButtonRect(triggerId, zoom, height);
        int pad = (int)(ToolbarPopupPadding * zoom);
        int w, h;
        switch (kind)
        {
            case ToolbarPopupKind.ToolbarPopupColor:
                {
                    int colorRows = (ToolbarColors.Length + ToolbarColorColumns - 1) / ToolbarColorColumns;
                    int cell = (int)(ToolbarColorCellSize * zoom);
                    w = pad * 2 + ToolbarColorColumns * cell;
                    h = pad * 2 + colorRows * cell;
                    break;
                }
            case ToolbarPopupKind.ToolbarPopupFont:
                {
                    w = (int)(150 * zoom);
                    int itemH = (int)(ToolbarPopupItemHeight * zoom);
                    int fullH = pad * 2 + ToolbarFontNames.Length * itemH;
                    // Keep the popup inside the control; long lists of installed fonts
                    // are navigated with the mouse wheel (see OnMouseWheel).
                    int maxH = Math.Max(itemH * 3, Height - height - (int)(4 * zoom));
                    h = Math.Min(fullH, maxH);
                    break;
                }
            default:
                {
                    int itemW = (int)(ToolbarSizeItemWidth * zoom);
                    int sizeRows = (ToolbarFontSizes.Length + ToolbarSizeColumns - 1) / ToolbarSizeColumns;
                    w = pad * 2 + ToolbarSizeColumns * itemW;
                    h = pad * 2 + sizeRows * (int)(ToolbarPopupItemHeight * zoom);
                    break;
                }
        }

        int x = triggerRect.X;
        if (x + w > Width)
            x = Math.Max(0, Width - w);

        return new Rectangle(x, height, w, h);
    }

    /// <summary>
    /// Loads (and caches) the toolbar SVG icon for the given button id.
    /// </summary>
    /// <param name="id">Toolbar button identifier (0-11).</param>
    /// <returns>The loaded icon, or <c>null</c> when the id has no icon or loading failed.</returns>
    private SvgImage? ToolbarIcon(int id)
    {
        if (id < 0 || id >= ToolbarIconFiles.Length)
            return null;
        _toolbarIcons ??= new Dictionary<string, SvgImage?>(StringComparer.Ordinal);
        var fileName = ToolbarIconFiles[id];
        if (!_toolbarIcons.TryGetValue(fileName, out var icon))
        {
            icon = SvgImage.FromSvgResource($"OldSchoolForms.Ui.Resources.Icons.Toolbar.{fileName}.svg", 16);
            _toolbarIcons[fileName] = icon;
        }
        return icon;
    }

    /// <summary>
    /// Determines which item of the currently open toolbar popup (if any) is under the given point.
    /// </summary>
    /// <param name="x">Mouse X coordinate.</param>
    /// <param name="y">Mouse Y coordinate.</param>
    /// <param name="zoom">Current zoom factor.</param>
    /// <param name="height">Toolbar height.</param>
    /// <returns>The hovered color/font/size index, or -1 when no popup item is hovered.</returns>
    private int HitTestToolbarPopup(int x, int y, float zoom, int height)
    {
        int pad = (int)(ToolbarPopupPadding * zoom);
        if (_toolbarColorPickerOpen)
        {
            var rect = GetToolbarPopupRect(ToolbarPopupKind.ToolbarPopupColor, zoom, height);
            if (x >= rect.X && x <= rect.Right && y >= rect.Y && y <= rect.Bottom)
            {
                int cell = (int)(ToolbarColorCellSize * zoom);
                int col = (x - rect.X - pad) / cell;
                int row = (y - rect.Y - pad) / cell;
                int rows = (ToolbarColors.Length + ToolbarColorColumns - 1) / ToolbarColorColumns;
                if (col >= 0 && col < ToolbarColorColumns && row >= 0 && row < rows)
                    return row * ToolbarColorColumns + col;
            }
        }
        else if (_toolbarFontPopupOpen)
        {
            var rect = GetToolbarPopupRect(ToolbarPopupKind.ToolbarPopupFont, zoom, height);
            if (x >= rect.X && x <= rect.Right && y >= rect.Y && y <= rect.Bottom)
            {
                int itemH = (int)(ToolbarPopupItemHeight * zoom);
                int scroll = (int)(_toolbarFontPopupScroll * zoom);
                int idx = (y - rect.Y - pad + scroll) / itemH;
                if (idx >= 0 && idx < ToolbarFontNames.Length)
                    return idx;
            }
        }
        else if (_toolbarSizePopupOpen)
        {
            var rect = GetToolbarPopupRect(ToolbarPopupKind.ToolbarPopupSize, zoom, height);
            if (x >= rect.X && x <= rect.Right && y >= rect.Y && y <= rect.Bottom)
            {
                int itemW = (int)(ToolbarSizeItemWidth * zoom);
                int itemH = (int)(ToolbarPopupItemHeight * zoom);
                int col = (x - rect.X - pad) / itemW;
                int row = (y - rect.Y - pad) / itemH;
                int rows = (ToolbarFontSizes.Length + ToolbarSizeColumns - 1) / ToolbarSizeColumns;
                if (col >= 0 && col < ToolbarSizeColumns && row >= 0 && row < rows)
                    return row * ToolbarSizeColumns + col;
            }
        }
        return -1;
    }

    /// <summary>
    /// Handles toolbar button clicks.
    /// </summary>
    /// <param name="id">Button identifier.</param>
    /// <param name="zoom">Current zoom factor.</param>
    private void HandleToolbarButton(int id, float zoom)
    {
        switch (id)
        {
            case 0: ApplyFormat("bold"); break;
            case 1: ApplyFormat("italic"); break;
            case 2: ApplyFormat("underline"); break;
            case 3: ApplyFormat("strikethrough"); break;
            case 4: ApplyFormat("insertUnorderedList"); break;
            case 5: ApplyFormat("insertOrderedList"); break;
            case 6: ApplyFormat("indent"); break;
            case 7: ApplyFormat("outdent"); break;
            case 8: ApplyFormat("align", "left"); break;
            case 9: ApplyFormat("align", "center"); break;
            case 10: ApplyFormat("align", "right"); break;
            case 11:
                _toolbarColorPickerOpen = !_toolbarColorPickerOpen;
                _toolbarFontPopupOpen = false;
                _toolbarSizePopupOpen = false;
                _toolbarPopupHover = -1;
                break;
            case 12:
                _toolbarFontPopupOpen = !_toolbarFontPopupOpen;
                _toolbarColorPickerOpen = false;
                _toolbarSizePopupOpen = false;
                _toolbarPopupHover = -1;
                if (_toolbarFontPopupOpen)
                    ScrollFontPopupToCurrent(zoom);
                break;
            case 13:
                _toolbarSizePopupOpen = !_toolbarSizePopupOpen;
                _toolbarColorPickerOpen = false;
                _toolbarFontPopupOpen = false;
                _toolbarPopupHover = -1;
                break;
        }
    }

    /// <summary>
    /// Scrolls the font family popup so that the font family currently active at the
    /// cursor is visible when the popup opens.
    /// </summary>
    /// <param name="zoom">Current zoom factor.</param>
    private void ScrollFontPopupToCurrent(float zoom)
    {
        _toolbarFontPopupScroll = 0;
        int toolbarHeight = ShowToolbar ? (int)(28 * zoom) : 0;
        var rect = GetToolbarPopupRect(ToolbarPopupKind.ToolbarPopupFont, zoom, toolbarHeight);
        int visibleH = (int)(rect.Height / zoom);
        int current = Array.IndexOf(ToolbarFontNames, _engine.GetFontFamilyAtCursor());
        if (current < 0)
            return;
        int visibleItems = Math.Max(1, visibleH / ToolbarPopupItemHeight);
        int target = Math.Max(0, current - visibleItems / 2);
        int fullH = ToolbarPopupPadding * 2 + ToolbarFontNames.Length * ToolbarPopupItemHeight;
        int maxScroll = Math.Max(0, fullH - visibleH);
        _toolbarFontPopupScroll = Math.Min(target * ToolbarPopupItemHeight, maxScroll);
    }

    /// <summary>
    /// Renders the internal formatting toolbar.
    /// </summary>
    /// <param name="g">Target graphics.</param>
    /// <param name="zoom">Current zoom factor.</param>
    /// <param name="height">Toolbar height.</param>
    private void RenderToolbar(Graphics g, float zoom, int height)
    {
        var theme = ThemeManager.CurrentTheme;
        g.FillRectangle(theme.ControlBackground, 0, 0, Width, height);
        g.DrawLine(theme.MenuSeparator, 0, height - 1, Width, height - 1);

        int btnSize = (int)(22 * zoom);
        int btnY = (height - btnSize) / 2;
        int iconPx = (int)(14 * zoom);
        string currentFontName = _engine.GetFontFamilyAtCursor();
        string currentSizeText = _engine.GetFontSizeAtCursor().ToString("0.#");

        for (int id = 0; id < ToolbarButtonCount; id++)
        {
            var rect = new Rectangle(GetToolbarButtonX(id, zoom), btnY, ToolbarItemWidth(id, zoom), btnSize);

            // Theme-aware hover highlight (replaces the previous hard-coded gray)
            if (_toolbarHoverButton == id)
                g.FillRectangle(theme.HoverHighlight, rect.X, rect.Y, rect.Width, rect.Height);

            if (id <= 10)
            {
                // Formatting icon buttons (bold, italic, underline, strike, lists, indent, align)
                var icon = ToolbarIcon(id);
                if (icon != null)
                {
                    int ix = rect.X + (rect.Width - iconPx) / 2;
                    int iy = rect.Y + (btnSize - iconPx) / 2;
                    g.DrawImage(icon, ix, iy, iconPx, iconPx);
                }
            }
            else if (id == 11)
            {
                // Color button: icon plus a bar reflecting the currently picked color
                var icon = ToolbarIcon(id);
                if (icon != null)
                {
                    int ix = rect.X + (rect.Width - iconPx) / 2;
                    int iy = rect.Y + (btnSize - iconPx) / 2 - (int)(2 * zoom);
                    g.DrawImage(icon, ix, iy, iconPx, iconPx);
                }
                if (_toolbarColorPickerIndex >= 0 && _toolbarColorPickerIndex < ToolbarColors.Length)
                {
                    int barH = Math.Max(1, (int)(2 * zoom));
                    int barW = rect.Width - (int)(10 * zoom);
                    g.FillRectangle(ToolbarColors[_toolbarColorPickerIndex], rect.X + (rect.Width - barW) / 2, rect.Bottom - barH - (int)(2 * zoom), barW, barH);
                }
            }
            else
            {
                // Dropdown buttons (12 = font, 13 = size) show the current selection
                RenderToolbarDropdown(g, theme, rect, id, currentFontName, currentSizeText, zoom, btnSize);
            }

            // Button border
            g.DrawRectangle(theme.MenuSeparator, rect.X, rect.Y, rect.Width - 1, rect.Height - 1);

            // Group separator after strikethrough (3), outdent (7), right align (10) and color (11)
            if (id is 3 or 7 or 10 or 11)
            {
                int sx = rect.Right + ToolbarGapAfter(id, zoom) / 2;
                g.DrawLine(theme.MenuSeparator, sx, btnY + 3, sx, btnY + btnSize - 3);
            }
        }
    }

    /// <summary>
    /// Renders a toolbar dropdown button (font family or font size) showing the current selection and a down arrow.
    /// </summary>
    /// <param name="g">Target graphics.</param>
    /// <param name="theme">The active theme.</param>
    /// <param name="rect">The dropdown button rectangle.</param>
    /// <param name="id">Toolbar button identifier (12 = font, 13 = size).</param>
    /// <param name="currentFontName">The font family at the cursor.</param>
    /// <param name="currentSizeText">The formatted font size at the cursor.</param>
    /// <param name="zoom">Current zoom factor.</param>
    /// <param name="btnSize">The button size in pixels.</param>
    private void RenderToolbarDropdown(Graphics g, Theme theme, Rectangle rect, int id, string currentFontName, string currentSizeText, float zoom, int btnSize)
    {
        int pad = (int)(6 * zoom);
        int arrowSize = (int)(6 * zoom);
        int textW = rect.Width - pad * 2 - arrowSize - (int)(6 * zoom);

        string text = id == 12 ? currentFontName : currentSizeText;
        var textFont = id == 12 && !string.IsNullOrEmpty(currentFontName)
            ? new Font(currentFontName, 9, FontStyle.Regular)
            : new Font("Arial", 9, FontStyle.Regular);

        var sz = g.MeasureString(text, textFont, zoom);
        if (sz.width > textW)
        {
            // Truncate with an ellipsis so the label never overflows the dropdown
            string t = text;
            while (t.Length > 1 && g.MeasureString(t + "...", textFont, zoom).width > textW)
                t = t.Substring(0, t.Length - 1);
            text = t + "...";
            sz = g.MeasureString(text, textFont, zoom);
        }

        int tx = rect.X + pad;
        int ty = rect.Y + (btnSize - sz.height) / 2;
        g.DrawString(text, textFont, theme.ControlText, tx, ty);

        // Down arrow (chevron) on the right
        int ax = rect.Right - pad - arrowSize;
        int ay = rect.Y + (btnSize - arrowSize) / 2;
        g.DrawLine(theme.ControlText, ax, ay + arrowSize / 3, ax + arrowSize / 2, ay + 2 * arrowSize / 3);
        g.DrawLine(theme.ControlText, ax + arrowSize / 2, ay + 2 * arrowSize / 3, ax + arrowSize, ay + arrowSize / 3);
    }

    /// <summary>
    /// Renders the open toolbar popup (color picker, font list or size list) on top of the content.
    /// The popup is clipped to the control bounds so it never bleeds onto sibling controls, and sized
    /// to fit all of its entries so nothing overflows the popup edges.
    /// </summary>
    /// <param name="g">Target graphics.</param>
    /// <param name="zoom">Current zoom factor.</param>
    /// <param name="height">Toolbar height.</param>
    private void RenderToolbarPopups(Graphics g, float zoom, int height)
    {
        var theme = ThemeManager.CurrentTheme;
        int pad = (int)(ToolbarPopupPadding * zoom);

        g.SetClip(new Rectangle(0, 0, Width, Height));

        if (_toolbarColorPickerOpen)
        {
            var rect = GetToolbarPopupRect(ToolbarPopupKind.ToolbarPopupColor, zoom, height);
            g.FillRectangle(theme.ControlBackground, rect.X, rect.Y, rect.Width, rect.Height);
            g.DrawRectangle(theme.MenuSeparator, rect.X, rect.Y, rect.Width - 1, rect.Height - 1);

            int cell = (int)(ToolbarColorCellSize * zoom);
            int swatch = cell - (int)(6 * zoom);
            int hoverPad = (int)(2 * zoom);
            for (int i = 0; i < ToolbarColors.Length; i++)
            {
                int col = i % ToolbarColorColumns;
                int row = i / ToolbarColorColumns;
                int cx = rect.X + pad + col * cell;
                int cy = rect.Y + pad + row * cell;
                if (_toolbarPopupHover == i)
                    g.FillRectangle(theme.HoverHighlight, cx - hoverPad, cy - hoverPad, swatch + hoverPad * 2, swatch + hoverPad * 2);
                g.FillRectangle(ToolbarColors[i], cx, cy, swatch, swatch);
                g.DrawRectangle(theme.MenuSeparator, cx, cy, swatch, swatch);
            }
        }
        else if (_toolbarFontPopupOpen)
        {
            var rect = GetToolbarPopupRect(ToolbarPopupKind.ToolbarPopupFont, zoom, height);
            g.FillRectangle(theme.ControlBackground, rect.X, rect.Y, rect.Width, rect.Height);
            g.DrawRectangle(theme.MenuSeparator, rect.X, rect.Y, rect.Width - 1, rect.Height - 1);

            int itemH = (int)(ToolbarPopupItemHeight * zoom);
            int scroll = (int)(_toolbarFontPopupScroll * zoom);
            // Clip to the popup interior so scrolled-out items never bleed over the border.
            g.SetClip(new Rectangle(rect.X + 1, rect.Y + 1, rect.Width - 2, rect.Height - 2));
            for (int i = 0; i < ToolbarFontNames.Length; i++)
            {
                int iy = rect.Y + pad + i * itemH - scroll;
                if (iy + itemH < rect.Y || iy > rect.Bottom)
                    continue;
                if (_toolbarPopupHover == i)
                    g.FillRectangle(theme.HoverHighlight, rect.X + 1, iy, rect.Width - 2, itemH);
                // Render each font name in its own typeface (WYSIWYG)
                var itemFont = new Font(ToolbarFontNames[i], 9, FontStyle.Regular);
                var sz = g.MeasureString(ToolbarFontNames[i], itemFont, zoom);
                g.DrawString(ToolbarFontNames[i], itemFont, theme.ControlText, rect.X + pad, iy + (itemH - sz.height) / 2);
            }
            g.ResetClip();
        }
        else if (_toolbarSizePopupOpen)
        {
            var rect = GetToolbarPopupRect(ToolbarPopupKind.ToolbarPopupSize, zoom, height);
            g.FillRectangle(theme.ControlBackground, rect.X, rect.Y, rect.Width, rect.Height);
            g.DrawRectangle(theme.MenuSeparator, rect.X, rect.Y, rect.Width - 1, rect.Height - 1);

            int itemW = (int)(ToolbarSizeItemWidth * zoom);
            int itemH = (int)(ToolbarPopupItemHeight * zoom);
            var font = new Font("Arial", 9, FontStyle.Regular);
            for (int i = 0; i < ToolbarFontSizes.Length; i++)
            {
                int col = i % ToolbarSizeColumns;
                int row = i / ToolbarSizeColumns;
                int cx = rect.X + pad + col * itemW;
                int cy = rect.Y + pad + row * itemH;
                if (_toolbarPopupHover == i)
                    g.FillRectangle(theme.HoverHighlight, cx, cy, itemW, itemH);
                var sz = g.MeasureString(ToolbarFontSizes[i], font, zoom);
                g.DrawString(ToolbarFontSizes[i], font, theme.ControlText, cx + (itemW - sz.width) / 2, cy + (itemH - sz.height) / 2);
            }
        }

        g.ResetClip();
    }
}

/// <summary>
/// Defines how hyperlinks are handled when clicked.
/// </summary>
public enum LinkBehavior
{
    /// <summary>No action on link click.</summary>
    None,
    /// <summary>Raise the LinkClick event.</summary>
    RaiseEvent,
    /// <summary>Open the link in the default browser.</summary>
    OpenInBrowser
}

 /// <summary>
/// Provides data for the <see cref="HtmlBox.LinkClick"/> event.
/// </summary>
public class HtmlLinkEventArgs : EventArgs
{
    /// <summary>The URL of the clicked link.</summary>
    public string Url { get; }

    /// <summary>Gets the <see cref="HyperlinkRun"/> that was clicked, or null.</summary>
    public HyperlinkRun? Link { get; }

    /// <summary>Gets or sets whether the link click has been handled.</summary>
    public bool Handled { get; set; }

    /// <summary>Initializes a new instance of <see cref="HtmlLinkEventArgs"/>.</summary>
    /// <param name="url">The URL of the clicked hyperlink.</param>
    /// <param name="link">The <see cref="HyperlinkRun"/> that was clicked, or null.</param>
    public HtmlLinkEventArgs(string url, HyperlinkRun? link)
    {
        Url = url;
        Link = link;
    }
}

/// <summary>
/// Provides data for HTML parsing errors.
/// </summary>
public class HtmlErrorEventArgs : EventArgs
{
    /// <summary>Gets the list of error messages.</summary>
    public List<string> Errors { get; }

    /// <summary>Initializes a new instance of <see cref="HtmlErrorEventArgs"/>.</summary>
    public HtmlErrorEventArgs(List<string> errors)
    {
        Errors = errors;
    }
}
