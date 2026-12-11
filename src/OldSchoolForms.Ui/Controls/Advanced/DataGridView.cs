using System.ComponentModel;
using OldSchoolForms.Ui.Controls.Basic;
using OldSchoolForms.Ui.Core;
using OldSchoolForms.Ui.Data;
using OldSchoolForms.Ui.Design;
using OldSchoolForms.Ui.Theming;
using Graphics = OldSchoolForms.Ui.Rendering.Graphics;

namespace OldSchoolForms.Ui.Controls.Advanced;

/// <summary>
/// Represents a data grid control that displays a customizable table of rows and columns.
/// Supports column and row headers, grid lines, sorting, multi-level grouping with a drag-and-drop grouping bar,
/// in-place cell editing (text, combo box, check box, date/time picker, and button cells),
/// data binding to IEnumerable/IBindingList/BindingSource sources, and an optional "new row" placeholder.
/// </summary>
[ToolboxIcon("OldSchoolForms.Ui.Resources.Icons.Controls.ctrl_datagrid.svg")]
public class DataGridView : ContainerControl
{
    private readonly DataGridViewColumnCollection _columns;
    private readonly DataGridViewRowCollection _rows;
    private int _selectedRowIndex = -1;
    private int _selectedColumnIndex = -1;
    private int _rowHeight = 30;
    private object? _dataSource;
    private IBindingList? _previousBindingList;
    private BindingSource? _boundBindingSource;
    private string _dataMember = string.Empty;
    private bool _dataSourceUpdating;
    private bool _allowUserToAddRows = true;
    private bool _allowUserToDeleteRows = true;
    private bool _readOnly;
    private bool _multiSelect;
    private bool _columnHeadersVisible = true;
    private bool _rowHeadersVisible = true;
    private bool _showGridLines = true;
    private DataGridViewSelectionMode _selectionMode = DataGridViewSelectionMode.RowHeaderSelect;
    private int _horizontalScrollOffset;
    private const int DividerThreshold = 5;
    private const int MinColumnWidth = 20;
    private int _resizingColumnIndex = -1;
    private int _resizeStartMouseX;
    private int _resizeStartWidth;
    private readonly ScrollBarEngine _vScrollBar = new();
    private ScrollBarContext? _scrollBarContext;
    private int _sortColumnIndex = -1;
    private bool _sortAscending = true;
    private readonly List<int> _groupedColumnIndices = new();
    private readonly List<DataGridViewGroup> _groupRoots = new();
    private readonly List<DataGridViewGroup> _allGroups = new();
    private bool _showGroupingBar;
    private Font _groupHeaderFont = Font.Default;
    private Color _groupHeaderForeColor = Color.FromArgb(0, 0, 0);
    private Color _groupHeaderBackColor = Color.FromArgb(230, 230, 235);
    private bool _groupHeaderForeColorSet;
    private bool _groupHeaderBackColorSet;
    private DataGridViewContentAlignment _groupHeaderTextAlign = DataGridViewContentAlignment.Left;
    private int _groupHeaderHeight = 30;
    private int _groupHeaderIndent = 20;
    private int _groupingBarHeight = 30;
    private int _secondarySortColumnIndex = -1;
    private bool _secondarySortAscending = true;
    private int _dragSourceColumnIndex = -1;
    private int _dragStartX;
    private int _dragStartY;
    private int _dragCurrentX;
    private int _dragCurrentY;
    private bool _isDraggingIntoBar;
    private bool _isDraggingPillOut;
    private int _dragRemoveLevelIndex = -1;
    private const int DragThreshold = 8;

    // Cell editing
    private Control? _editingControl;
    private int _editingRowIndex = -1;
    private int _editingColumnIndex = -1;
    private object? _originalCellValue;
    private bool _suppressEndEdit;

    // Button cell hover/pressed tracking
    private int _hotButtonRow = -1;
    private int _hotButtonCol = -1;
    private int _pressedButtonRow = -1;
    private int _pressedButtonCol = -1;

    private ScrollBarContext VScrollBarContext => _scrollBarContext ??= new ScrollBarContext(this);

    /// <summary>
    /// Initializes a new instance of the <see cref="DataGridView"/> class.
    /// Creates the column and row collections, applies the current theme's colors, sets the default size
    /// to 400x200, enables tab stops, and configures the vertical scroll bar's small and large change values.
    /// </summary>
    public DataGridView()
    {
        _columns = new DataGridViewColumnCollection(Invalidate);
        _rows = new DataGridViewRowCollection(Invalidate);
        var theme = ThemeManager.CurrentTheme;
        _backColor = theme.TextBoxBackground;
        _groupHeaderForeColor = theme.DataGridViewGroupHeaderText;
        _groupHeaderBackColor = theme.DataGridViewGroupHeaderBackground;
        Size = new Size(400, 200);
        TabStop = true;
        _vScrollBar.SmallChange = _rowHeight;
        _vScrollBar.LargeChange = _rowHeight * 3;
        _vScrollBar.Scroll += (s, e) => Invalidate();
    }

    /// <summary>
    /// Applies theme-derived appearance when the active theme changes.
    /// The background, foreground, and group header colors are only updated when they have not been
    /// explicitly set by the user. If grouping is active, the group tree is rebuilt; otherwise the control is invalidated.
    /// </summary>
    /// <param name="newTheme">The new theme to apply.</param>
    public override void OnThemeChanged(Theme newTheme)
    {
        if (!_backColorSet) _backColor = newTheme.TextBoxBackground;
        if (!_foreColorSet) _foreColor = newTheme.ControlText;
        if (!_groupHeaderForeColorSet) _groupHeaderForeColor = newTheme.DataGridViewGroupHeaderText;
        if (!_groupHeaderBackColorSet) _groupHeaderBackColor = newTheme.DataGridViewGroupHeaderBackground;
        if (_groupedColumnIndices.Count > 0) BuildGroups();
        else Invalidate();
    }

    /// <summary>
    /// Gets the collection of columns displayed by the grid.
    /// </summary>
    [EditorButton]
    public DataGridViewColumnCollection Columns => _columns;
    /// <summary>
    /// Gets the collection of rows displayed by the grid.
    /// </summary>
    public DataGridViewRowCollection Rows => _rows;

    /// <summary>
    /// Gets or sets the index of the selected row, or -1 when no row is selected.
    /// The setter ignores values outside the valid range (-1 up to the row count minus one).
    /// Setting a valid index raises <see cref="SelectionChanged"/> and repaints the grid.
    /// </summary>
    public int SelectedRowIndex
    {
        get => _selectedRowIndex;
        set
        {
            if (value >= -1 && value < _rows.Count)
            {
                _selectedRowIndex = value;
                OnSelectionChanged();
                Invalidate();
            }
        }
    }

    /// <summary>
    /// Gets or sets the index of the selected column, or -1 when no column is selected.
    /// The setter ignores values outside the valid range (-1 up to the column count minus one).
    /// Setting a valid index raises <see cref="SelectionChanged"/> and repaints the grid.
    /// </summary>
    public int SelectedColumnIndex
    {
        get => _selectedColumnIndex;
        set
        {
            if (value >= -1 && value < _columns.Count)
            {
                _selectedColumnIndex = value;
                OnSelectionChanged();
                Invalidate();
            }
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether the user can add new rows.
    /// When enabled, a placeholder row marked with an asterisk is displayed below the last row,
    /// and clicking it adds a new empty row. Default is true.
    /// </summary>
    public bool AllowUserToAddRows
    {
        get => _allowUserToAddRows;
        set { if (_allowUserToAddRows != value) { _allowUserToAddRows = value; Invalidate(); } }
    }

    /// <summary>
    /// Gets or sets a value indicating whether the user can delete rows. Default is true.
    /// </summary>
    public bool AllowUserToDeleteRows
    {
        get => _allowUserToDeleteRows;
        set { if (_allowUserToDeleteRows != value) { _allowUserToDeleteRows = value; Invalidate(); } }
    }

    /// <summary>
    /// Gets or sets a value indicating whether the grid is read-only.
    /// When true, cell editing is prevented and <see cref="BeginEdit"/> does nothing.
    /// </summary>
    public bool ReadOnly
    {
        get => _readOnly;
        set { if (_readOnly != value) { _readOnly = value; Invalidate(); } }
    }

    /// <summary>
    /// Gets or sets a value indicating whether multiple rows or cells can be selected at once. Default is false.
    /// </summary>
    public bool MultiSelect
    {
        get => _multiSelect;
        set { if (_multiSelect != value) { _multiSelect = value; Invalidate(); } }
    }

    /// <summary>
    /// Gets or sets a value indicating whether the column header row is displayed. Default is true.
    /// </summary>
    public bool ColumnHeadersVisible
    {
        get => _columnHeadersVisible;
        set { _columnHeadersVisible = value; Invalidate(); }
    }

    /// <summary>
    /// Gets or sets a value indicating whether the row header column, which displays 1-based row numbers, is displayed. Default is true.
    /// </summary>
    public bool RowHeadersVisible
    {
        get => _rowHeadersVisible;
        set { _rowHeadersVisible = value; Invalidate(); }
    }

    /// <summary>
    /// Gets or sets a value indicating whether horizontal and vertical grid lines are drawn between cells. Default is true.
    /// </summary>
    public bool ShowGridLines
    {
        get => _showGridLines;
        set { _showGridLines = value; Invalidate(); }
    }

    /// <summary>
    /// Gets or sets how selection is performed within the grid. Default is <see cref="DataGridViewSelectionMode.RowHeaderSelect"/>.
    /// </summary>
    public DataGridViewSelectionMode SelectionMode
    {
        get => _selectionMode;
        set { if (_selectionMode != value) { _selectionMode = value; Invalidate(); } }
    }

    /// <summary>
    /// Gets or sets the data source that provides the rows displayed by the grid.
    /// Setting this property rebuilds the row collection from the source (any IEnumerable except string),
    /// subscribes to list change notifications when the source implements IBindingList,
    /// and synchronizes the selection with the position of a BindingSource when applicable.
    /// </summary>
    public object? DataSource
    {
        get => _dataSource;
        set
        {
            if (_dataSource != value)
            {
                _dataSource = value;
                OnDataSourceChanged();
                OnPropertyChanged(nameof(DataSource));
            }
        }
    }

    /// <summary>
    /// Gets or sets the name of the list or table member within the data source to which the grid is bound.
    /// </summary>
    public string DataMember
    {
        get => _dataMember;
        set
        {
            if (_dataMember != value)
            {
                _dataMember = value;
                OnPropertyChanged(nameof(DataMember));
                Invalidate();
            }
        }
    }

    /// <summary>
    /// Gets the currently selected row, or null when no valid row is selected.
    /// </summary>
    public DataGridViewRow? SelectedRow => _selectedRowIndex >= 0 && _selectedRowIndex < _rows.Count
        ? _rows[_selectedRowIndex] : null;

    /// <summary>
    /// Gets the value of the cell at the current row and column selection,
    /// or null when no row or no valid column is selected.
    /// </summary>
    public object? SelectedValue => SelectedRow != null && _selectedColumnIndex >= 0 && _selectedColumnIndex < _columns.Count
        ? SelectedRow.Cells[_selectedColumnIndex]?.Value : null;

    /// <summary>
    /// Gets a read-only list of the column indices currently used for grouping, in grouping level order.
    /// </summary>
    public IReadOnlyList<int> GroupedColumnIndices => _groupedColumnIndices;
    /// <summary>
    /// Gets a read-only list of the root-level groups currently displayed by the grid.
    /// </summary>
    public IReadOnlyList<DataGridViewGroup> GroupRoots => _groupRoots;

    /// <summary>
    /// Adds the column at the specified index as a new grouping level.
    /// The call is ignored when the index is out of range, the column is not groupable,
    /// or the column is already grouped. Rebuilds the group tree and repaints the grid.
    /// </summary>
    /// <param name="columnIndex">The zero-based index of the column to group by.</param>
    public void AddGroupColumn(int columnIndex)
    {
        if (columnIndex < 0 || columnIndex >= _columns.Count) return;
        if (!_columns[columnIndex].Groupable) return;
        if (_groupedColumnIndices.Contains(columnIndex)) return;
        _groupedColumnIndices.Add(columnIndex);
        BuildGroups();
        Invalidate();
    }

    /// <summary>
    /// Removes the grouping level at the specified index. Out-of-range indices are ignored.
    /// Rebuilds the group tree and repaints the grid.
    /// </summary>
    /// <param name="levelIndex">The zero-based index of the grouping level to remove.</param>
    public void RemoveGroupColumn(int levelIndex)
    {
        if (levelIndex < 0 || levelIndex >= _groupedColumnIndices.Count) return;
        _groupedColumnIndices.RemoveAt(levelIndex);
        BuildGroups();
        Invalidate();
    }

    /// <summary>
    /// Removes all grouping levels and the group tree, resets the secondary sort column,
    /// and clears the sort indicators of all columns. Does nothing when no grouping is applied.
    /// </summary>
    public void ClearGrouping()
    {
        if (_groupedColumnIndices.Count == 0) return;
        _groupedColumnIndices.Clear();
        _groupRoots.Clear();
        _allGroups.Clear();
        _secondarySortColumnIndex = -1;
        ClearSortColumns();
        Invalidate();
    }

    /// <summary>
    /// Gets or sets a value indicating whether the grouping bar is displayed above the column headers.
    /// The grouping bar shows pills for the grouped columns, and columns can be dragged onto it to create groups. Default is false.
    /// </summary>
    public bool ShowGroupingBar
    {
        get => _showGroupingBar;
        set { if (_showGroupingBar != value) { _showGroupingBar = value; Invalidate(); } }
    }

    /// <summary>
    /// Gets or sets the height, in pixels, of the grouping bar. Default is 30.
    /// Values less than or equal to zero are ignored.
    /// </summary>
    public int GroupingBarHeight
    {
        get => _groupingBarHeight;
        set { if (_groupingBarHeight != value && value > 0) { _groupingBarHeight = value; Invalidate(); } }
    }

    /// <summary>
    /// Gets or sets the font used to render group header text.
    /// Setting null restores <see cref="Font.Default"/>.
    /// </summary>
    public Font GroupHeaderFont
    {
        get => _groupHeaderFont;
        set { if (_groupHeaderFont != value) { _groupHeaderFont = value ?? Font.Default; Invalidate(); } }
    }

    /// <summary>
    /// Gets or sets the foreground color of group header text.
    /// Once set explicitly, the theme no longer overrides this color. The default comes from the current theme.
    /// </summary>
    public Color GroupHeaderForeColor
    {
        get => _groupHeaderForeColor;
        set { _groupHeaderForeColor = value; _groupHeaderForeColorSet = true; Invalidate(); }
    }

    /// <summary>
    /// Gets or sets the background color of group headers.
    /// Once set explicitly, the theme no longer overrides this color. The default comes from the current theme.
    /// </summary>
    public Color GroupHeaderBackColor
    {
        get => _groupHeaderBackColor;
        set { _groupHeaderBackColor = value; _groupHeaderBackColorSet = true; Invalidate(); }
    }

    /// <summary>
    /// Gets or sets the horizontal alignment of group header text. Default is <see cref="DataGridViewContentAlignment.Left"/>.
    /// </summary>
    public DataGridViewContentAlignment GroupHeaderTextAlign
    {
        get => _groupHeaderTextAlign;
        set { if (_groupHeaderTextAlign != value) { _groupHeaderTextAlign = value; Invalidate(); } }
    }

    /// <summary>
    /// Gets or sets the height, in pixels, of group header rows. Default is 30.
    /// Values less than or equal to zero are ignored.
    /// </summary>
    public int GroupHeaderHeight
    {
        get => _groupHeaderHeight;
        set { if (_groupHeaderHeight != value && value > 0) { _groupHeaderHeight = value; Invalidate(); } }
    }

    /// <summary>
    /// Gets or sets the additional horizontal indent, in pixels, applied per grouping level to group headers. Default is 20.
    /// Negative values are ignored.
    /// </summary>
    public int GroupHeaderIndent
    {
        get => _groupHeaderIndent;
        set { if (_groupHeaderIndent != value && value >= 0) { _groupHeaderIndent = value; Invalidate(); } }
    }

    /// <summary>
    /// Gets whether a cell is currently being edited.
    /// </summary>
    public bool IsCurrentCellInEditMode => _editingControl != null;

    /// <summary>
    /// Gets or sets how cell editing is triggered.
    /// Default is <see cref="DataGridViewEditMode.EditOnEnter"/>.
    /// </summary>
    public DataGridViewEditMode EditMode { get; set; } = DataGridViewEditMode.EditOnEnter;

    /// <summary>
    /// Occurs when the selected row or column changes.
    /// </summary>
    public event EventHandler? SelectionChanged;
    /// <summary>
    /// Occurs when the user clicks a cell in the grid.
    /// </summary>
    public event EventHandler? CellClick;
    /// <summary>
    /// Occurs before a cell is painted, allowing custom rendering of the cell.
    /// </summary>
    /// <remarks>
    /// Set the <c>Handled</c> property of the event arguments to true to suppress the default cell painting.
    /// </remarks>
    public event EventHandler<DataGridViewCellPaintingEventArgs>? CellPainting;
    /// <summary>
    /// Occurs after the value of a cell has changed, for example after a commit or a check box toggle.
    /// </summary>
    public event EventHandler<DataGridViewCellEventArgs>? CellValueChanged;
    /// <summary>
    /// Occurs when the user clicks a column header. The row index of the event arguments is -1.
    /// </summary>
    public event EventHandler<DataGridViewCellEventArgs>? ColumnHeaderMouseClick;
    /// <summary>
    /// Occurs when group headers are formatted while the group tree is rebuilt.
    /// Handlers can customize the header text, font, and colors of each group.
    /// </summary>
    public event EventHandler<DataGridViewGroupHeaderFormattingEventArgs>? GroupHeaderFormatting;

    /// <summary>
    /// Occurs when a cell enters edit mode.
    /// </summary>
    /// <remarks>
    /// The event arguments identify the cell that started editing by its column and row index.
    /// </remarks>
    public event EventHandler<DataGridViewCellEventArgs>? CellBeginEdit;

    /// <summary>
    /// Occurs when a cell exits edit mode.
    /// </summary>
    /// <remarks>
    /// Raised after the edit has been committed or cancelled and the editing control has been removed.
    /// </remarks>
    public event EventHandler<DataGridViewCellEventArgs>? CellEndEdit;

    /// <summary>
    /// Occurs when a cell value needs to be formatted for display.
    /// Handle this event to customize the displayed value.
    /// </summary>
    /// <remarks>
    /// Set <c>FormattingApplied</c> to true and replace <c>Value</c> to override the default formatting.
    /// </remarks>
    public event EventHandler<DataGridViewCellFormattingEventArgs>? CellFormatting;

    /// <summary>
    /// Occurs when a cell value needs to be parsed from the editing control back to the data source.
    /// Handle this event to customize how editor values are converted.
    /// </summary>
    /// <remarks>
    /// Set <c>ParsingApplied</c> to true and replace <c>Value</c> to override the parsed value.
    /// </remarks>
    public event EventHandler<DataGridViewCellParsingEventArgs>? CellParsing;

    /// <summary>
    /// Occurs when a data operation error occurs during cell editing (e.g., invalid value conversion).
    /// If unhandled, a message box is shown and the original cell value is restored.
    /// </summary>
    /// <remarks>
    /// Set <c>Handled</c> to true to suppress the default error message box.
    /// </remarks>
    public event EventHandler<DataGridViewDataErrorEventArgs>? DataError;

    /// <summary>
    /// Occurs when a button cell is clicked.
    /// </summary>
    /// <remarks>
    /// The event arguments identify the button cell that was clicked by its column and row index.
    /// </remarks>
    public event EventHandler<DataGridViewCellEventArgs>? CellButtonClick;

    /// <summary>
    /// Raises the <see cref="SelectionChanged"/> event.
    /// When the grid is data-bound, the position of the underlying BindingSource or CurrencyManager
    /// is synchronized with the selected row before the event is raised.
    /// </summary>
    protected virtual void OnSelectionChanged()
    {
        if (!_dataSourceUpdating && _dataSource != null && _selectedRowIndex >= 0)
        {
            if (_dataSource is BindingSource bs) { bs.Position = _selectedRowIndex; }
            else
            {
                var form = FindForm();
                if (form?.BindingContext != null)
                {
                    try
                    {
                        var mgr = form.BindingContext[_dataSource] as CurrencyManager;
                        if (mgr != null) mgr.Position = _selectedRowIndex;
                    }
                    catch { }
                }
            }
        }
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Raises the <see cref="CellClick"/> event.
    /// </summary>
    /// <param name="e">The event data identifying the clicked cell.</param>
    protected virtual void OnCellClick(DataGridViewCellEventArgs e) => CellClick?.Invoke(this, e);
    /// <summary>
    /// Raises the <see cref="CellValueChanged"/> event.
    /// </summary>
    /// <param name="e">The event data identifying the cell whose value changed.</param>
    protected virtual void OnCellValueChanged(DataGridViewCellEventArgs e) => CellValueChanged?.Invoke(this, e);
    /// <summary>
    /// Raises the <see cref="ColumnHeaderMouseClick"/> event.
    /// </summary>
    /// <param name="e">The event data identifying the clicked column header.</param>
    protected virtual void OnColumnHeaderMouseClick(DataGridViewCellEventArgs e) => ColumnHeaderMouseClick?.Invoke(this, e);
    /// <summary>
    /// Raises the <see cref="CellBeginEdit"/> event.
    /// </summary>
    /// <param name="e">The event data identifying the cell that entered edit mode.</param>
    protected virtual void OnCellBeginEdit(DataGridViewCellEventArgs e) => CellBeginEdit?.Invoke(this, e);
    /// <summary>
    /// Raises the <see cref="CellEndEdit"/> event.
    /// </summary>
    /// <param name="e">The event data identifying the cell that exited edit mode.</param>
    protected virtual void OnCellEndEdit(DataGridViewCellEventArgs e) => CellEndEdit?.Invoke(this, e);
    /// <summary>
    /// Raises the <see cref="CellFormatting"/> event.
    /// </summary>
    /// <param name="e">The event data carrying the cell value to be formatted.</param>
    protected virtual void OnCellFormatting(DataGridViewCellFormattingEventArgs e) => CellFormatting?.Invoke(this, e);
    /// <summary>
    /// Raises the <see cref="CellParsing"/> event.
    /// </summary>
    /// <param name="e">The event data carrying the raw editor value to be parsed.</param>
    protected virtual void OnCellParsing(DataGridViewCellParsingEventArgs e) => CellParsing?.Invoke(this, e);
    /// <summary>
    /// Raises the <see cref="DataError"/> event.
    /// </summary>
    /// <param name="e">The event data carrying the error and the affected cell.</param>
    protected virtual void OnDataError(DataGridViewDataErrorEventArgs e) => DataError?.Invoke(this, e);
    /// <summary>
    /// Raises the <see cref="CellButtonClick"/> event.
    /// </summary>
    /// <param name="e">The event data identifying the clicked button cell.</param>
    protected virtual void OnCellButtonClick(DataGridViewCellEventArgs e) => CellButtonClick?.Invoke(this, e);
    /// <summary>
    /// Raises the <see cref="GroupHeaderFormatting"/> event.
    /// </summary>
    /// <param name="e">The event data carrying the group header properties to be formatted.</param>
    protected virtual void OnGroupHeaderFormatting(DataGridViewGroupHeaderFormattingEventArgs e) => GroupHeaderFormatting?.Invoke(this, e);
    /// <summary>
    /// Raises the <see cref="CellPainting"/> event.
    /// </summary>
    /// <param name="e">The event data carrying the graphics context and bounds of the cell to paint.</param>
    protected virtual void OnCellPainting(DataGridViewCellPaintingEventArgs e) => CellPainting?.Invoke(this, e);

    private int GetDataAreaY() => (_showGroupingBar ? _groupingBarHeight : 0) + (_columnHeadersVisible ? _rowHeight : 0);

    private int GetTotalContentHeight()
    {
        if (_groupedColumnIndices.Count > 0)
            return CalculateTreeContentHeight(_groupRoots) + (_allowUserToAddRows ? _rowHeight : 0);
        return _rows.Count * _rowHeight + (_allowUserToAddRows ? _rowHeight : 0);
    }

    /// <summary>
    /// Renders the entire grid: background and border, optional grouping bar, column headers with
    /// sort indicators, row content (flat or grouped, including check box, button, and formatted text cells),
    /// the optional "new row" placeholder, grid lines, the vertical scroll bar, and the focus rectangle
    /// around the current cell when the control has focus.
    /// </summary>
    /// <param name="g">The graphics context to render into.</param>
    public override void Render(Graphics g)
    {
        if (!Visible) return;
        var theme = ThemeManager.CurrentTheme;
        float zoom = EffectiveZoom;
        int gbH = _showGroupingBar ? _groupingBarHeight : 0;
        int hH = _columnHeadersVisible ? _rowHeight : 0;
        int daY = gbH + hH;
        int rhw = _rowHeadersVisible ? 40 : 0;
        bool grouped = _groupedColumnIndices.Count > 0;
        int tch = GetTotalContentHeight();
        int dH = Height - daY;
        bool needVS = tch > dH;
        int sbw = needVS ? 16 : 0;
        int dw = Width - rhw - sbw;
        _vScrollBar.ViewSize = dH;
        _vScrollBar.ContentSize = tch;
        g.FillRectangle(BackColor, 0, 0, Width, Height);
        g.DrawRectangle(theme.DataGridViewBorder, 0, 0, Width, Height, theme.ControlBorderWidth);
        if (_showGroupingBar) RenderGroupingBar(g, theme, zoom, gbH, sbw);
        if (_columnHeadersVisible)
        {
            g.FillRectangle(theme.ControlBackground, 0, gbH, Width - sbw, hH);
            g.DrawLine(theme.DataGridViewHeaderSeparator, 0, daY, Width - sbw, daY);
            if (_rowHeadersVisible) g.DrawLine(theme.DataGridViewBorder, rhw, gbH, rhw, daY);
            g.SetClip(new Rectangle(rhw, gbH, dw, hH));
            int cx = rhw - _horizontalScrollOffset;
            for (int c = 0; c < _columns.Count; c++)
            {
                int cw = _columns[c].Width;
                if (cx + cw > rhw && cx < rhw + dw)
                {
                    int dx = Math.Max(cx, rhw);
                    int dw2 = Math.Min(cx + cw, rhw + dw) - dx;
                    if (dw2 > 0)
                    {
                        g.DrawLine(theme.DataGridViewBorder, dx + dw2, gbH, dx + dw2, daY);
                        g.SetClip(new Rectangle(dx, gbH, dw2, hH));
                        var f = _columns[c].HeaderCell?.Font ?? EffectiveFont;
                        var ht = _columns[c].HeaderText;
                        bool arrow = _columns[c].SortOrder != SortOrder.None;
                        float agx = 0, amy = 0, ahh = 0, ahw = 0;
                        int sgw = 0;
                        if (arrow) { ahh = 3.5f; ahw = 4.5f; sgw = (int)(ahw * 2) + 6; agx = dx + dw2 - sgw + 3; amy = gbH + hH / 2f; }
                        ht = TruncateText(ht, f, zoom, _columns[c].TextAlign, dw2 - 8 - sgw);
                        float htx = GetAlignedX(ht, f, zoom, _columns[c].TextAlign, dx, dw2 - sgw, 4);
                        g.DrawString(ht, f, theme.DataGridViewHeaderText, htx, gbH + CoordinateTransform.CenterVertically(0, hH, f, zoom));
                        if (arrow)
                        {
                            if (_columns[c].SortOrder == SortOrder.Ascending)
                                g.FillTriangle(theme.DataGridViewSortArrow, agx, amy + ahh, agx + ahw * 2, amy + ahh, agx + ahw, amy - ahh);
                            else
                                g.FillTriangle(theme.DataGridViewSortArrow, agx, amy - ahh, agx + ahw * 2, amy - ahh, agx + ahw, amy + ahh);
                        }
                        g.ResetClip();
                    }
                }
                cx += cw;
            }
            g.ResetClip();
        }
        if (grouped) { g.SetClip(new Rectangle(0, daY, Width - sbw, dH)); RenderGroupedContent(g, theme, zoom, daY, dH, rhw, dw); }
        else RenderFlatContent(g, theme, zoom, daY, dH, rhw, dw);
        if (_allowUserToAddRows)
        {
            int ny = daY + tch - _vScrollBar.Value - _rowHeight;
            if (ny + _rowHeight > daY && ny < daY + dH)
            {
                g.FillRectangle(theme.DataGridViewAddNewRowBackground, rhw, ny, dw, _rowHeight);
                g.DrawLine(theme.DataGridViewAddNewRowSeparator, rhw, ny, rhw + dw, ny);
                g.DrawString("*", EffectiveFont, theme.DataGridViewAddNewRowAsterisk, rhw + 4, ny + (_rowHeight - 12 * zoom) / 2f);
                if (_rowHeadersVisible) { g.FillRectangle(theme.ControlBackground, 0, ny, rhw, _rowHeight); g.DrawLine(theme.DataGridViewBorder, 0, ny + _rowHeight - 1, rhw, ny + _rowHeight - 1); }
            }
        }
        g.ResetClip();
        if (_rowHeadersVisible) g.DrawLine(theme.DataGridViewBorder, rhw, daY, rhw, daY + dH);
        RenderDragIndicator(g, theme, zoom);
        if (needVS) { _vScrollBar.Render(g, new Rectangle(Width - sbw, daY, sbw, dH), theme); }
        if (Focused)
        {
            g.DrawRectangle(theme.TextBoxFocusBorder, 0, 0, Width, Height, theme.ControlBorderWidth);
            RenderCurrentCellFocus(g, theme, daY, rhw, dw);
        }
        base.Render(g);
    }

    private void RenderGroupingBar(Graphics g, Theme theme, float zoom, int bh, int sbw)
    {
        g.FillRectangle(theme.DataGridViewGroupingBarBackground, 0, 0, Width - sbw, bh);
        g.DrawLine(theme.DataGridViewHeaderSeparator, 0, bh, Width - sbw, bh);
        if (_groupedColumnIndices.Count > 0)
        {
            int px = 4;
            for (int i = 0; i < _groupedColumnIndices.Count; i++)
            {
                int ci = _groupedColumnIndices[i];
                string pt = _columns[ci].HeaderText;
                int tw = CoordinateTransform.MeasureText(pt, _groupHeaderFont, zoom).width;
                int pw = tw + 24;
                int ph = bh - 6;
                int py = (bh - ph) / 2;
                var pbg = (i == _dragRemoveLevelIndex && _isDraggingPillOut) ? Color.FromArgb(255, 100, 100) : theme.DataGridViewGroupingBarPillBackground;
                g.FillRectangle(pbg, px, py, pw, ph);
                g.DrawRectangle(theme.DataGridViewBorder, px, py, pw, ph, 1);
                g.DrawString(pt, _groupHeaderFont, theme.DataGridViewGroupingBarText, px + 4, py + (ph - _groupHeaderFont.Size * zoom) / 2f);
                g.DrawString("\u00D7", _groupHeaderFont, theme.DataGridViewGroupingBarText, px + pw - 16, py + (ph - _groupHeaderFont.Size * zoom) / 2f);
                px += pw + 4;
            }
        }
        else
        {
            const string hint = "Spalte hierher ziehen zum Gruppieren";
            g.DrawString(hint, _groupHeaderFont, theme.DataGridViewGroupingBarText, 4, (bh - _groupHeaderFont.Size * zoom) / 2f);
        }
        // Highlight grouping bar when dragging a column over it
        if (_isDraggingIntoBar && _dragCurrentY >= 0 && _dragCurrentY < bh)
        {
            g.FillRectangle(Color.FromArgb(60, 100, 180, 255), 0, 0, Width - sbw, bh);
        }
    }

    private void RenderDragIndicator(Graphics g, Theme theme, float zoom)
    {
        if (!_isDraggingIntoBar || _dragSourceColumnIndex < 0) return;
        int ci = _dragSourceColumnIndex;
        if (ci >= _columns.Count) return;
        string text = _columns[ci].HeaderText;
        var font = _groupHeaderFont;
        int tw = CoordinateTransform.MeasureText(text, font, zoom).width;
        int pw = tw + 16;
        int ph = _groupingBarHeight;
        int px = _dragCurrentX - pw / 2;
        int py = _dragCurrentY - ph / 2;
        g.FillRectangle(Color.FromArgb(200, 80, 120, 200), px, py, pw, ph);
        g.DrawRectangle(theme.DataGridViewBorder, px, py, pw, ph, 1);
        g.DrawString(text, font, Color.White, px + 4, py + (ph - font.Size * zoom) / 2f);
    }

    private void RenderFlatContent(Graphics g, Theme theme, float zoom, int daY, int dH, int rhw, int dw)
    {
        int so = _vScrollBar.Value;
        int rs = Math.Max(0, so / _rowHeight);
        int re = Math.Min(_rows.Count, rs + (dH / _rowHeight) + 2);
        if (_rowHeadersVisible)
        {
            g.SetClip(new Rectangle(0, daY, rhw, dH));
            for (int i = rs; i < re; i++)
            {
                int y = daY + i * _rowHeight - so;
                bool sel = i == _selectedRowIndex;
                var bg = sel ? theme.Highlight : theme.ControlBackground;
                g.FillRectangle(bg, 0, y, rhw, _rowHeight);
                g.DrawLine(theme.DataGridViewBorder, 0, y + _rowHeight - 1, rhw, y + _rowHeight - 1);
                g.DrawString((i + 1).ToString(), EffectiveFont, sel ? theme.HighlightText : theme.DataGridViewRowHeaderText, 4, y + (int)CoordinateTransform.CenterVertically(0, _rowHeight, EffectiveFont, zoom));
            }
            g.ResetClip();
        }
        g.SetClip(new Rectangle(rhw, daY, dw, dH));
        for (int i = rs; i < re; i++)
        {
            int y = daY + i * _rowHeight - so;
            bool sel = i == _selectedRowIndex;
            if (sel) g.FillRectangle(theme.Highlight, rhw, y, dw, _rowHeight);
            else if (i % 2 == 1) g.FillRectangle(theme.AlternateRow, rhw, y, dw, _rowHeight);
        }
        if (_showGridLines)
        {
            for (int i = rs; i < re; i++)
            {
                int y = daY + i * _rowHeight - so;
                g.DrawLine(theme.GridLine, rhw, y + _rowHeight, rhw + dw, y + _rowHeight);
                int x = rhw - _horizontalScrollOffset;
                for (int c = 0; c < _columns.Count; c++)
                {
                    int cw = _columns[c].Width;
                    if (x + cw > rhw && x < rhw + dw) { int dx = Math.Max(x, rhw); if (!(dx == rhw && _rowHeadersVisible)) g.DrawLine(theme.GridLineVertical, dx, y, dx, y + _rowHeight); }
                    x += cw;
                }
            }
        }
        for (int i = rs; i < re; i++)
        {
            int y = daY + i * _rowHeight - so;
            bool sel = i == _selectedRowIndex;
            var tc = sel ? theme.HighlightText : theme.DataGridViewCellText;
            int x = rhw - _horizontalScrollOffset;
            for (int c = 0; c < _columns.Count; c++)
            {
                int cw = _columns[c].Width;
                if (x + cw > rhw && x < rhw + dw)
                {
                    int dx = Math.Max(x, rhw);
                    int dw2 = Math.Min(x + cw, rhw + dw) - dx;
                    if (dw2 > 0)
                    {
                        // Skip rendering text for the cell currently being edited (editing control overlays it)
                        if (!(i == _editingRowIndex && c == _editingColumnIndex))
                        {
                            var cellPaintArgs = new DataGridViewCellPaintingEventArgs(c, i, g, new Rectangle(dx, y, dw2, _rowHeight));
                            OnCellPainting(cellPaintArgs);
                            if (!cellPaintArgs.Handled)
                            {
                                var cell = _rows[i].Cells.Count > c ? _rows[i].Cells[c] : null;
                                var cd = _columns[c];
                                if (cd.CellEditType == DataGridViewColumnEditType.CheckBox || cell?.Value is bool)
                                {
                                    bool isChecked = cell?.Value is bool bv && bv;
                                    RenderCheckBoxCell(g, theme, isChecked, dx, y, dw2, _rowHeight);
                                }
                                else if (cd.CellEditType == DataGridViewColumnEditType.Button)
                                {
                                    string btnText = cd.ButtonText ?? cell?.Value?.ToString() ?? "";
                                    RenderButtonCell(g, theme, btnText, cd.ButtonIcon, dx, y, dw2, _rowHeight, zoom, EffectiveFont, i, c);
                                }
                                else
                                {
                                    var fmtVal = cell?.Value;
                                    var fmtStr = cd.FormatString;
                                    var fmtArgs = new DataGridViewCellFormattingEventArgs(c, i, cell?.Value, fmtStr);
                                    OnCellFormatting(fmtArgs);
                                    if (!fmtArgs.FormattingApplied)
                                    {
                                        fmtVal = FormatCellValue(fmtArgs.Value, fmtStr ?? fmtArgs.FormatString);
                                    }
                                    else
                                    {
                                        fmtVal = fmtArgs.Value;
                                    }
                                    var f = EffectiveFont;
                                    int av = dw2 - 8;
                                    string display = TruncateText(fmtVal?.ToString() ?? "", f, zoom, cd.TextAlign, av > 0 ? av : 0);
                                    float tx = GetAlignedX(display, f, zoom, cd.TextAlign, dx, dw2, 4);
                                    g.DrawString(display, f, tc, tx, y + (int)CoordinateTransform.CenterVertically(0, _rowHeight, f, zoom));
                                }
                            }
                        }
                    }
                }
                x += cw;
            }
        }
        g.ResetClip();
    }

    private void RenderGroupedContent(Graphics g, Theme theme, float zoom, int daY, int dH, int rhw, int dw)
    {
        int so = _vScrollBar.Value;
        int ve = so + dH;
        int cp = 0;
        int gr = 0;
        foreach (var group in _groupRoots)
            RenderGroupRecursive(g, theme, zoom, group, daY, so, ve, rhw, dw, dH, ref cp, ref gr);
    }

    private void RenderGroupRecursive(Graphics g, Theme theme, float zoom, DataGridViewGroup group, int daY, int so, int ve, int rhw, int dw, int dH, ref int cp, ref int gr)
    {
        int hy = daY + cp - so;
        if (cp + _groupHeaderHeight > so && cp < ve)
        {
            var bg = group.CustomBackColor ?? _groupHeaderBackColor;
            var fg = group.CustomForeColor ?? _groupHeaderForeColor;
            var f = group.CustomFont ?? _groupHeaderFont;
            int indent = group.Level * _groupHeaderIndent;
            string txt = group.CustomHeaderText ?? "";
            g.FillRectangle(bg, 0, hy, Width, _groupHeaderHeight);
            g.DrawLine(theme.DataGridViewHeaderSeparator, 0, hy + _groupHeaderHeight - 1, Width, hy + _groupHeaderHeight - 1);
            string ind = group.IsCollapsed ? "\u25B6 " : "\u25BC ";
            int iw = CoordinateTransform.MeasureText(ind, f, zoom).width;
            g.DrawString(ind, f, fg, indent + 4, hy + CoordinateTransform.CenterVertically(0, _groupHeaderHeight, f, zoom));
            int tx = indent + 4 + iw;
            float ty = hy + CoordinateTransform.CenterVertically(0, _groupHeaderHeight, f, zoom);
            int mw = Width - tx - 8;
            string disp = TruncateText(txt, f, zoom, DataGridViewContentAlignment.Left, mw);
            g.DrawString(disp, f, fg, tx, ty);
            if (group.IsCollapsed)
            {
                string cnt = $" [{group.TotalRowCount}]";
                g.DrawString(cnt, f, fg, tx + CoordinateTransform.MeasureText(txt, f, zoom).width + 4, ty);
            }
        }
        cp += _groupHeaderHeight;
        if (!group.IsCollapsed && cp < ve)
        {
            if (group.ChildGroups.Count > 0)
            {
                foreach (var child in group.ChildGroups)
                {
                    RenderGroupRecursive(g, theme, zoom, child, daY, so, ve, rhw, dw, dH, ref cp, ref gr);
                    if (cp >= ve + _rowHeight) break;
                }
            }
            else
            {
                foreach (int ri in group.RowIndices)
                {
                    int ry = daY + cp - so;
                    if (cp + _rowHeight > so && cp < ve)
                    {
                        bool sel = ri == _selectedRowIndex;
                        bool alt = gr % 2 == 1;
                        if (_rowHeadersVisible)
                        {
                            g.SetClip(new Rectangle(0, daY, rhw, dH));
                            var hbg = sel ? theme.Highlight : theme.ControlBackground;
                            g.FillRectangle(hbg, 0, ry, rhw, _rowHeight);
                            g.DrawLine(theme.DataGridViewBorder, 0, ry + _rowHeight - 1, rhw, ry + _rowHeight - 1);
                            g.DrawString((gr + 1).ToString(), EffectiveFont, sel ? theme.HighlightText : theme.DataGridViewRowHeaderText, 4, ry + (int)CoordinateTransform.CenterVertically(0, _rowHeight, EffectiveFont, zoom));
                            g.ResetClip();
                        }
                        g.SetClip(new Rectangle(rhw, daY, dw, dH));
                        if (sel) g.FillRectangle(theme.Highlight, rhw, ry, dw, _rowHeight);
                        else if (alt) g.FillRectangle(theme.AlternateRow, rhw, ry, dw, _rowHeight);
                        if (_showGridLines) g.DrawLine(theme.GridLine, rhw, ry + _rowHeight, rhw + dw, ry + _rowHeight);
                        int x = rhw - _horizontalScrollOffset;
                        for (int c = 0; c < _columns.Count; c++)
                        {
                            int cw = _columns[c].Width;
                            if (x + cw > rhw && x < rhw + dw)
                            {
                                int dx = Math.Max(x, rhw);
                                int dw2 = Math.Min(x + cw, rhw + dw) - dx;
                                if (dw2 > 0 && _showGridLines && !(dx == rhw && _rowHeadersVisible)) g.DrawLine(theme.GridLineVertical, dx, ry, dx, ry + _rowHeight);
                                if (dw2 > 0)
                                {
                                    // Skip rendering text for the cell currently being edited
                                    if (!(ri == _editingRowIndex && c == _editingColumnIndex))
                                    {
                                        var cellPaintArgs = new DataGridViewCellPaintingEventArgs(c, ri, g, new Rectangle(dx, ry, dw2, _rowHeight));
                                        OnCellPainting(cellPaintArgs);
                                        if (!cellPaintArgs.Handled)
                                        {
                                            var cell = _rows[ri].Cells.Count > c ? _rows[ri].Cells[c] : null;
                                            var cd = _columns[c];
                                            if (cd.CellEditType == DataGridViewColumnEditType.CheckBox || cell?.Value is bool)
                                            {
                                                bool isChecked = cell?.Value is bool bv && bv;
                                                RenderCheckBoxCell(g, theme, isChecked, dx, ry, dw2, _rowHeight);
                                            }
                                            else if (cd.CellEditType == DataGridViewColumnEditType.Button)
                                            {
                                                string btnText = cd.ButtonText ?? cell?.Value?.ToString() ?? "";
                                                RenderButtonCell(g, theme, btnText, cd.ButtonIcon, dx, ry, dw2, _rowHeight, zoom, EffectiveFont, ri, c);
                                            }
                                            else
                                            {
                                                var fmtVal = cell?.Value;
                                                var fmtStr = cd.FormatString;
                                                var fmtArgs = new DataGridViewCellFormattingEventArgs(c, ri, cell?.Value, fmtStr);
                                                OnCellFormatting(fmtArgs);
                                                if (!fmtArgs.FormattingApplied)
                                                {
                                                    fmtVal = FormatCellValue(fmtArgs.Value, fmtStr ?? fmtArgs.FormatString);
                                                }
                                                else
                                                {
                                                    fmtVal = fmtArgs.Value;
                                                }
                                                var f = EffectiveFont;
                                                var tc = sel ? theme.HighlightText : theme.DataGridViewCellText;
                                                int av = dw2 - 8;
                                                string display = TruncateText(fmtVal?.ToString() ?? "", f, zoom, cd.TextAlign, av > 0 ? av : 0);
                                                float tx = GetAlignedX(display, f, zoom, cd.TextAlign, dx, dw2, 4);
                                                g.DrawString(display, f, tc, tx, ry + (int)CoordinateTransform.CenterVertically(0, _rowHeight, f, zoom));
                                            }
                                        }
                                    }
                                }
                            }
                            x += cw;
                        }
                        g.ResetClip();
                    }
                    cp += _rowHeight;
                    gr++;
                    if (cp >= ve + _rowHeight) break;
                }
            }
        }
        else if (group.IsCollapsed) { cp += GroupSubtreeHeight(group) - _groupHeaderHeight; gr += group.TotalRowCount; }
    }

    /// <summary>
    /// Handles mouse-down input. Commits a pending edit when the click is outside the editing control,
    /// forwards clicks on the vertical scroll bar, starts column resizing on header dividers,
    /// handles grouping bar pill clicks (remove or drag-out), handles column header clicks
    /// (raises <see cref="ColumnHeaderMouseClick"/> and toggles sorting), and selects the clicked cell,
    /// group header (collapse/expand), or button cell (raises <see cref="CellButtonClick"/>).
    /// Clicking the "new row" placeholder adds a row. Depending on <see cref="EditMode"/>,
    /// editing may start immediately after selection.
    /// </summary>
    /// <param name="e">A <see cref="MouseEventArgs"/> carrying the mouse position, or another event arguments type.</param>
    protected internal override void OnMouseDown(EventArgs e)
    {
        var m = e as MouseEventArgs;
        if (m == null) { base.OnMouseDown(e); return; }

        // If editing, check if click is outside the editing control → commit
        if (IsCurrentCellInEditMode && _editingControl != null)
        {
            if (!_editingControl.Bounds.Contains(m.X, m.Y))
            {
                EndEdit(true);
            }
            else
            {
                // Click is inside editing control — let container routing handle it
                base.OnMouseDown(e);
                return;
            }
        }

        int gbH = _showGroupingBar ? _groupingBarHeight : 0;
        int hH = _columnHeadersVisible ? _rowHeight : 0;
        int daY = gbH + hH;
        int rhw = _rowHeadersVisible ? 40 : 0;
        int tch = GetTotalContentHeight();
        int dH = Height - daY;
        bool needVS = tch > dH;
        int sbw = needVS ? 16 : 0;
        if (needVS && m.X >= Width - sbw) { _vScrollBar.HandleMouseDown(new Point(m.X, m.Y), new Rectangle(Width - sbw, daY, sbw, dH), VScrollBarContext); return; }
        int dc = GetDividerColumnIndex(m.X);
        if (dc >= 0 && _columns[dc].Resizable) { _resizingColumnIndex = dc; _resizeStartMouseX = m.X; _resizeStartWidth = _columns[dc].Width; var f = FindForm(); if (f != null) f.CaptureControl = this; return; }
        if (_showGroupingBar && m.Y < gbH) { HandleGroupingBarClick(m); return; }
        int col = GetColumnIndexAtX(m.X);
        bool grouped = _groupedColumnIndices.Count > 0;
        if (m.Y >= gbH && m.Y < daY && col >= 0 && col < _columns.Count)
        {
            if (_showGroupingBar && col >= 0) { _dragSourceColumnIndex = col; _dragStartX = m.X; _dragStartY = m.Y; }
            OnColumnHeaderMouseClick(new DataGridViewCellEventArgs(col, -1));
            if (_columns[col].Sortable)
            {
                if (grouped)
                {
                    if (!_groupedColumnIndices.Contains(col))
                    {
                        if (col == _secondarySortColumnIndex) _secondarySortAscending = !_secondarySortAscending;
                        else { _secondarySortColumnIndex = col; _secondarySortAscending = true; }
                        ClearSortColumns(); _columns[col].SortOrder = _secondarySortAscending ? SortOrder.Ascending : SortOrder.Descending; SortRowsWithinGroups(); Invalidate();
                    }
                }
                else
                {
                    if (col == _sortColumnIndex) _sortAscending = !_sortAscending;
                    else { ClearSortColumns(); _sortColumnIndex = col; _sortAscending = true; }
                    _columns[col].SortOrder = _sortAscending ? SortOrder.Ascending : SortOrder.Descending; SortRows(); Invalidate();
                }
            }
            return;
        }
        if (m.Y >= daY)
        {
            if (grouped)
            {
                var hit = HitTestGroupTree(_groupRoots, m.Y - daY + _vScrollBar.Value);
                    if (hit.group != null)
                    {
                        if (hit.rowIndex < 0) { hit.group.IsCollapsed = !hit.group.IsCollapsed; Invalidate(); }
                        else if (hit.rowIndex < hit.group.RowIndices.Count)
                        {
                            int actual = hit.group.RowIndices[hit.rowIndex];
                            if (actual >= 0 && actual < _rows.Count && col >= 0 && col < _columns.Count) { _selectedRowIndex = actual; _selectedColumnIndex = col; OnCellClick(new DataGridViewCellEventArgs(col, actual)); OnSelectionChanged(); Invalidate(); }
                    }
                }
            }
            else
            {
                int row = (m.Y - daY + _vScrollBar.Value) / _rowHeight;
                if (row >= 0 && row < _rows.Count && col >= 0 && col < _columns.Count)
                {
                    // Handle button cell click
                    if (col < _columns.Count && _columns[col].CellEditType == DataGridViewColumnEditType.Button)
                    {
                        _pressedButtonRow = row;
                        _pressedButtonCol = col;
                        var f = FindForm();
                        if (f != null) f.CaptureControl = this;
                        _selectedRowIndex = row;
                        _selectedColumnIndex = col;
                        OnCellClick(new DataGridViewCellEventArgs(col, row));
                        OnSelectionChanged();
                        OnCellButtonClick(new DataGridViewCellEventArgs(col, row));
                        Invalidate();
                    }
                    else
                    {
                        _selectedRowIndex = row;
                        _selectedColumnIndex = col;
                        OnCellClick(new DataGridViewCellEventArgs(col, row));
                        OnSelectionChanged();
                        Invalidate();
                    }
                }
                else if (row >= _rows.Count && _allowUserToAddRows) AddRow();
            }
        }
        base.OnMouseDown(e);

        // After selection change, start editing if the clicked cell is editable
        bool justSelectedCell = _selectedRowIndex >= 0 && _selectedColumnIndex >= 0 && col >= 0;
       if (justSelectedCell && !IsCurrentCellInEditMode && CanEditCurrentCell())
        {
            bool shouldBeginEdit = EditMode == DataGridViewEditMode.EditOnEnter;
            if (!shouldBeginEdit && _columns!.Count > _selectedColumnIndex)
            {
#pragma warning disable CS8602
                var selectedCol = _columns[_selectedColumnIndex!];
#pragma warning restore CS8602
                if (selectedCol.CellEditType == DataGridViewColumnEditType.CheckBox)
                    shouldBeginEdit = true;
            }
            
            if (shouldBeginEdit)
            {
                BeginEdit();
            }
        }
    }

    private void HandleGroupingBarClick(MouseEventArgs m)
    {
        int px = 4;
        for (int i = 0; i < _groupedColumnIndices.Count; i++)
        {
            int ci = _groupedColumnIndices[i];
            string pt = _columns[ci].HeaderText;
            int tw = CoordinateTransform.MeasureText(pt, _groupHeaderFont, EffectiveZoom).width;
            int pw = tw + 24;
            int ph = _groupingBarHeight - 6;
            int py = (_groupingBarHeight - ph) / 2;
            int cx = px + pw - 16;
            if (m.X >= cx && m.X <= cx + 14 && m.Y >= py && m.Y <= py + ph) { RemoveGroupColumn(i); return; }
            if (m.X >= px && m.X <= px + pw && m.Y >= py && m.Y <= py + ph) { _isDraggingPillOut = true; _dragRemoveLevelIndex = i; _dragStartY = m.Y; var f = FindForm(); if (f != null) f.CaptureControl = this; return; }
            px += pw + 4;
        }
    }

    /// <summary>
    /// Handles mouse-up input. Finishes an in-progress column resize, completes a grouping drag
    /// (adds the dragged column as a group when released over the grouping bar, or removes a grouping
    /// pill when dragged out of the bar), forwards scroll bar releases, and clears button cell pressed state.
    /// </summary>
    /// <param name="e">A <see cref="MouseEventArgs"/> carrying the mouse position, or another event arguments type.</param>
    protected internal override void OnMouseUp(EventArgs e)
    {
        var m = e as MouseEventArgs;
        if (_isDraggingIntoBar)
        {
            _isDraggingIntoBar = false; var f = FindForm(); if (f != null) f.CaptureControl = null;
            if (m != null && _showGroupingBar && m.Y >= 0 && m.Y < _groupingBarHeight) AddGroupColumn(_dragSourceColumnIndex);
            _dragSourceColumnIndex = -1; Invalidate(); return;
        }
        if (_isDraggingPillOut)
        {
            _isDraggingPillOut = false; var f = FindForm(); if (f != null) f.CaptureControl = null;
            if (m != null) { int bh = _showGroupingBar ? _groupingBarHeight : 0; if (m.Y >= bh || m.Y < 0) RemoveGroupColumn(_dragRemoveLevelIndex); }
            _dragRemoveLevelIndex = -1; Invalidate(); return;
        }
        if (_resizingColumnIndex >= 0) { _resizingColumnIndex = -1; var f = FindForm(); if (f != null) f.CaptureControl = null; return; }
        if (_vScrollBar.IsDragging || _vScrollBar.IsUpButtonPressed || _vScrollBar.IsDownButtonPressed) _vScrollBar.HandleMouseUp(VScrollBarContext);
        if (_pressedButtonRow >= 0 || _pressedButtonCol >= 0)
        {
            _pressedButtonRow = -1;
            _pressedButtonCol = -1;
            Invalidate();
        }
        base.OnMouseUp(e);
    }

    /// <summary>
    /// Handles mouse-move input. Resizes the column being resized, drags the vertical scroll bar thumb,
    /// tracks a column drag toward the grouping bar or a grouping pill drag-out, shows the horizontal
    /// resize cursor over column dividers, and updates button cell hover state.
    /// </summary>
    /// <param name="e">A <see cref="MouseEventArgs"/> carrying the mouse position, or another event arguments type.</param>
    protected internal override void OnMouseMove(EventArgs e)
    {
        var m = e as MouseEventArgs;
        if (m == null) { base.OnMouseMove(e); return; }
        if (_resizingColumnIndex >= 0) { _columns[_resizingColumnIndex].Width = Math.Max(MinColumnWidth, _resizeStartWidth + m.X - _resizeStartMouseX); Invalidate(); return; }
        if (_vScrollBar.IsDragging)
        {
            int daY = GetDataAreaY(); int tch = GetTotalContentHeight(); int dH = Height - daY; bool needVS = tch > dH; int sbw = needVS ? 16 : 0;
            _vScrollBar.HandleMouseMove(new Point(m.X, m.Y), new Rectangle(Width - sbw, daY, sbw, dH), VScrollBarContext); return;
        }
        if (_dragSourceColumnIndex >= 0 && _showGroupingBar)
        {
            _dragCurrentX = m.X;
            _dragCurrentY = m.Y;
            if (Math.Abs(m.Y - _dragStartY) > DragThreshold && !_isDraggingIntoBar) { _isDraggingIntoBar = true; var f = FindForm(); if (f != null) f.CaptureControl = this; Invalidate(); return; }
            if (_isDraggingIntoBar) { Invalidate(); return; }
        }
        if (_isDraggingPillOut) { _dragCurrentX = m.X; _dragCurrentY = m.Y; if (Math.Abs(m.Y - _dragStartY) > DragThreshold) Invalidate(); return; }
        var form = FindForm();
        int dc = GetDividerColumnIndex(m.X);
        if (dc >= 0 && _columns[dc].Resizable) { if (form != null) form.Cursor = SystemCursorType.SizeWE; }
        else { if (form != null && form.Cursor == SystemCursorType.SizeWE) form.Cursor = null; }

        // Button cell hover tracking
        TrackButtonHover(m.X, m.Y);

        base.OnMouseMove(e);
    }

    /// <summary>
    /// Raises the MouseLeave event and clears button cell hover state.
    /// </summary>
    protected override void OnMouseLeave(EventArgs e)
    {
        if (_hotButtonRow >= 0 || _hotButtonCol >= 0)
        {
            _hotButtonRow = -1;
            _hotButtonCol = -1;
            Invalidate();
        }
        base.OnMouseLeave(e);
    }

    /// <summary>
    /// Handles mouse-wheel input. Forwards the wheel event to the editing control when the pointer is
    /// over it (so dropdowns can scroll); otherwise scrolls the vertical scroll bar when one is needed
    /// and not currently being dragged.
    /// </summary>
    /// <param name="e">A <see cref="MouseEventArgs"/> carrying the wheel delta, or another event arguments type.</param>
    protected internal override void OnMouseWheel(EventArgs e)
    {
        // Forward to editing control when active (needed for dropdown scroll)
        if (IsCurrentCellInEditMode && _editingControl != null)
        {
            var m = e as MouseEventArgs;
            if (m != null && _editingControl.Bounds.Contains(m.X, m.Y))
            {
                var local = new Point(m.X - _editingControl.X, m.Y - _editingControl.Y);
                var localArgs = new MouseEventArgs(m.Button, m.Clicks, local.X, local.Y, m.Delta);
                _editingControl.OnMouseWheel(localArgs);
                return;
            }
        }
        if (_vScrollBar.IsDragging) return;
        var me = e as MouseEventArgs;
        if (me != null) { int daY = GetDataAreaY(); _vScrollBar.ViewSize = Height - daY; _vScrollBar.ContentSize = GetTotalContentHeight(); if (_vScrollBar.NeedsScrollbar) _vScrollBar.HandleMouseWheel(me.Delta, VScrollBarContext); }
        base.OnMouseWheel(e);
    }

    /// <summary>
    /// Handles key-down input. While a cell is being edited, Tab and Enter commit the edit and move the
    /// selection, Escape cancels it, and all other keys are forwarded to the editing control.
    /// When not editing, arrow keys, Tab, Home, End, Page Up, and Page Down navigate the selection,
    /// F2 starts editing, Space toggles check box cells or opens a date picker drop-down,
    /// Ctrl+C copies the selected value, and printable characters start editing for editable cell types.
    /// </summary>
    /// <param name="e">A <see cref="KeyEventArgs"/> carrying the key code and modifiers.</param>
    protected internal override void OnKeyDown(KeyEventArgs e)
    {
        // When editing: handle commit/cancel/navigation, forward other keys to editing control
        if (IsCurrentCellInEditMode)
        {
            // Commit and navigate on Tab
            if (e.KeyCode == Keys.Tab)
            {
                e.Handled = true;
                EndEdit(true);
                int dir = e.Modifiers.HasFlag(ModifierKeys.Shift) ? -1 : 1;
                int nextCol = _selectedColumnIndex + dir;
                if (nextCol >= 0 && nextCol < _columns.Count)
                {
                    _selectedColumnIndex = nextCol;
                    OnSelectionChanged();
                    Invalidate();
                }
                else if (dir > 0 && _selectedRowIndex < _rows.Count - 1)
                {
                    _selectedRowIndex++;
                    _selectedColumnIndex = 0;
                    EnsureRowVisible(_selectedRowIndex);
                    OnSelectionChanged();
                    Invalidate();
                }
                else if (dir < 0 && _selectedRowIndex > 0)
                {
                    _selectedRowIndex--;
                    _selectedColumnIndex = _columns.Count - 1;
                    EnsureRowVisible(_selectedRowIndex);
                    OnSelectionChanged();
                    Invalidate();
                }
                return;
            }

            // EndEdit on Enter, move to next column (or next row at last column)
            if (e.KeyCode == Keys.Enter)
            {
                e.Handled = true;
                EndEdit(true);
                Focused = true;
                NavigateToNextCell();
                return;
            }

            // Cancel on Escape
            if (e.KeyCode == Keys.Escape)
            {
                e.Handled = true;
                EndEdit(false);
                return;
            }

            // Forward all other keys to the editing control via the normal ContainerControl routing
            base.OnKeyDown(e);
            return;
        }

        // Not editing — handle navigation
        switch (e.KeyCode)
        {
            case Keys.Tab:
            {
                e.Handled = true;
                int dir = e.Modifiers.HasFlag(ModifierKeys.Shift) ? -1 : 1;
                int nextCol = _selectedColumnIndex + dir;
                if (nextCol >= 0 && nextCol < _columns.Count)
                {
                    _selectedColumnIndex = nextCol;
                    OnSelectionChanged();
                    Invalidate();
                }
                else if (dir > 0 && _selectedRowIndex < _rows.Count - 1)
                {
                    _selectedRowIndex++;
                    _selectedColumnIndex = 0;
                    EnsureRowVisible(_selectedRowIndex);
                    OnSelectionChanged();
                    Invalidate();
                }
                else if (dir < 0 && _selectedRowIndex > 0)
                {
                    _selectedRowIndex--;
                    _selectedColumnIndex = _columns.Count - 1;
                    EnsureRowVisible(_selectedRowIndex);
                    OnSelectionChanged();
                    Invalidate();
                }
                break;
            }
            case Keys.Up:
                if (_rows.Count > 0)
                {
                    if (_selectedRowIndex > 0) { _selectedRowIndex--; }
                    else if (_selectedRowIndex < 0) { _selectedRowIndex = 0; _selectedColumnIndex = Math.Max(0, _selectedColumnIndex); }
                    EnsureRowVisible(_selectedRowIndex);
                    OnSelectionChanged(); Invalidate(); e.Handled = true;
                }
                break;
            case Keys.Down:
                if (_rows.Count > 0)
                {
                    if (_selectedRowIndex < _rows.Count - 1) { _selectedRowIndex++; }
                    else if (_selectedRowIndex < 0) { _selectedRowIndex = 0; _selectedColumnIndex = Math.Max(0, _selectedColumnIndex); }
                    EnsureRowVisible(_selectedRowIndex);
                    OnSelectionChanged(); Invalidate(); e.Handled = true;
                }
                break;
            case Keys.Left: if (_selectedColumnIndex >= 0) { if (_selectedColumnIndex > 0) { _selectedColumnIndex--; } else if (_selectedRowIndex > 0) { _selectedRowIndex--; _selectedColumnIndex = _columns.Count - 1; EnsureRowVisible(_selectedRowIndex); } OnSelectionChanged(); Invalidate(); e.Handled = true; } break;
            case Keys.Right: if (_selectedColumnIndex < _columns.Count) { if (_selectedColumnIndex < _columns.Count - 1) { _selectedColumnIndex++; } else if (_selectedRowIndex < _rows.Count - 1) { _selectedRowIndex++; _selectedColumnIndex = 0; EnsureRowVisible(_selectedRowIndex); } OnSelectionChanged(); Invalidate(); e.Handled = true; } break;
            case Keys.Home: if (_rows.Count > 0) { _selectedRowIndex = 0; _selectedColumnIndex = 0; _vScrollBar.Value = 0; _horizontalScrollOffset = 0; OnSelectionChanged(); Invalidate(); e.Handled = true; } break;
            case Keys.End: if (_rows.Count > 0) { _selectedRowIndex = _rows.Count - 1; _selectedColumnIndex = _columns.Count > 0 ? _columns.Count - 1 : 0; EnsureRowVisible(_selectedRowIndex); OnSelectionChanged(); Invalidate(); e.Handled = true; } break;
            case Keys.PageUp: if (_rows.Count > 0 && _selectedRowIndex > 0) { int vis = (Height - GetDataAreaY()) / _rowHeight; _selectedRowIndex = Math.Max(0, _selectedRowIndex - vis); EnsureRowVisible(_selectedRowIndex); OnSelectionChanged(); Invalidate(); e.Handled = true; } break;
            case Keys.PageDown: if (_rows.Count > 0 && _selectedRowIndex < _rows.Count - 1) { int vis = (Height - GetDataAreaY()) / _rowHeight; _selectedRowIndex = Math.Min(_rows.Count - 1, _selectedRowIndex + vis); EnsureRowVisible(_selectedRowIndex); OnSelectionChanged(); Invalidate(); e.Handled = true; } break;

            // F2 starts editing the current cell
            case Keys.F2:
                if (CanEditCurrentCell() && EditMode != DataGridViewEditMode.EditProgrammatically)
                {
                    BeginEdit();
                    e.Handled = true;
                }
                break;

            // Space toggles check box cell immediately
            case Keys.Space:
                if (CanEditCurrentCell())
                {
                    var col = _columns[_selectedColumnIndex];
                    if (col.CellEditType == DataGridViewColumnEditType.CheckBox)
                    {
                        BeginEdit(); // CheckBox toggles inline
                        e.Handled = true;
                    }
                    else if (col.CellEditType == DataGridViewColumnEditType.DateTimePicker && !col.ReadOnly)
                    {
                        BeginEdit();
                        if (_editingControl is DateTimePicker dtp)
                            dtp.OpenDropDown();
                        e.Handled = true;
                    }
                }
                break;
        }
        if (e.Modifiers.HasFlag(ModifierKeys.Control) && e.KeyCode == Keys.C) { Copy(); e.Handled = true; }

        // For printable-character keys, start editing and forward
        if (!e.Handled && !e.Modifiers.HasFlag(ModifierKeys.Control) && !e.Modifiers.HasFlag(ModifierKeys.Alt) &&
            (EditMode == DataGridViewEditMode.EditOnEnter || EditMode == DataGridViewEditMode.EditOnF2))
        {
            var k = e.KeyCode;
            if ((k >= Keys.D0 && k <= Keys.Z) || k == Keys.Delete || k == Keys.Back)
            {
                if (CanEditCurrentCell() && _columns[_selectedColumnIndex].CellEditType != DataGridViewColumnEditType.None &&
                    _columns[_selectedColumnIndex].CellEditType != DataGridViewColumnEditType.CheckBox)
                {
                    BeginEdit();
                    e.Handled = true;
                }
            }
        }

        base.OnKeyDown(e);
    }

    /// <summary>
    /// Handles text input. If the current cell is editable and not yet in edit mode,
    /// starts editing and forwards the text to the editing control.
    /// </summary>
    protected internal override void OnTextInput(string text)
    {
        if (!IsCurrentCellInEditMode && CanEditCurrentCell())
        {
            var col = _columns[_selectedColumnIndex];
            if (col.CellEditType == DataGridViewColumnEditType.TextBox ||
                col.CellEditType == DataGridViewColumnEditType.ComboBox)
            {
                BeginEdit();
                if (_editingControl != null)
                {
                    _editingControl.OnTextInput(text);
                    return;
                }
            }
        }

        if (IsCurrentCellInEditMode && _editingControl != null)
        {
            _editingControl.OnTextInput(text);
            return;
        }

        base.OnTextInput(text);
    }

    /// <summary>
    /// Handles the LostFocus event. Commits any pending cell edit.
    /// </summary>
    protected internal override void OnLostFocus(EventArgs e)
    {
        if (IsCurrentCellInEditMode && !_suppressEndEdit)
            EndEdit(true);
        base.OnLostFocus(e);
    }

    private bool CanEditCurrentCell()
    {
        if (_readOnly) return false;
        if (_selectedRowIndex < 0 || _selectedRowIndex >= _rows.Count) return false;
        if (_selectedColumnIndex < 0 || _selectedColumnIndex >= _columns.Count) return false;
        var col = _columns[_selectedColumnIndex];
        if (col.ReadOnly) return false;
        return col.CellEditType != DataGridViewColumnEditType.None;
    }

    /// <summary>
    /// Computes the screen-space bounds of the cell at the specified row and column within the DataGridView's coordinate space.
    /// </summary>
    private Rectangle GetCellBounds(int rowIndex, int columnIndex)
    {
        int gbH = _showGroupingBar ? _groupingBarHeight : 0;
        int hH = _columnHeadersVisible ? _rowHeight : 0;
        int daY = gbH + hH;
        int rhw = _rowHeadersVisible ? 40 : 0;

        int x = rhw - _horizontalScrollOffset;
        for (int c = 0; c < columnIndex; c++)
            x += _columns[c].Width;

        int y;

        if (_groupedColumnIndices.Count > 0)
            y = GetRowYInGroupedMode(rowIndex);
        else
            y = daY + rowIndex * _rowHeight - _vScrollBar.Value;

        return new Rectangle(x, y, _columns[columnIndex].Width, _rowHeight);
    }

    private int GetRowYInGroupedMode(int rowIndex)
    {
        int daY = GetDataAreaY();
        int so = _vScrollBar.Value;
        int pos = 0;
        foreach (var group in _groupRoots)
        {
            int result = WalkGroupForRowY(group, rowIndex, ref pos);
            if (result >= 0)
                return daY + result - so;
        }
        return daY;
    }

    private int WalkGroupForRowY(DataGridViewGroup group, int rowIndex, ref int pos)
    {
        pos += _groupHeaderHeight;
        if (group.IsCollapsed)
        {
            int subH = GroupSubtreeHeight(group) - _groupHeaderHeight;
            pos += subH;
            return -1;
        }
        if (group.ChildGroups.Count > 0)
        {
            foreach (var child in group.ChildGroups)
            {
                int result = WalkGroupForRowY(child, rowIndex, ref pos);
                if (result >= 0) return result;
            }
        }
        else
        {
            for (int i = 0; i < group.RowIndices.Count; i++)
            {
                if (group.RowIndices[i] == rowIndex)
                    return pos;
                pos += _rowHeight;
            }
        }
        return -1;
    }

    /// <summary>
    /// Begins editing the current cell, creating and positioning the appropriate editing control.
    /// </summary>
    public void BeginEdit()
    {
        if (IsCurrentCellInEditMode) return;
        if (!CanEditCurrentCell()) return;

        int row = _selectedRowIndex;
        int col = _selectedColumnIndex;
        if (row < 0 || col < 0) return;

        var cell = _rows[row].Cells.Count > col ? _rows[row].Cells[col] : null;
        if (cell == null) return;

        var column = _columns[col];
        _originalCellValue = cell.Value;
        _editingRowIndex = row;
        _editingColumnIndex = col;
        _editingControl = CreateEditingControl(column, cell);

        if (_editingControl == null)
        {
            // CheckBox/Button have no persistent editor; reset editing state so render doesn't skip this cell
            _editingRowIndex = -1;
            _editingColumnIndex = -1;
            _originalCellValue = null;
            return;
        }

        var bounds = GetCellBounds(row, col);

        // Clip to the grid content area
        int gbH = _showGroupingBar ? _groupingBarHeight : 0;
        int hH = _columnHeadersVisible ? _rowHeight : 0;
        int daY = gbH + hH;
        int clipX = _rowHeadersVisible ? 40 : 0;
        int clipW = Width - clipX - 16;
        int clipH = Height - daY;

        int ex = bounds.X;
        if (ex < clipX) ex = clipX;
        if (ex + bounds.Width > clipX + clipW) ex = clipX + clipW - bounds.Width;
        int ey = bounds.Y;
        if (ey < daY) ey = daY;
        if (ey + bounds.Height > daY + clipH) ey = daY + clipH - bounds.Height;

        _editingControl.Bounds = new Rectangle(ex, ey, bounds.Width, bounds.Height);
        Controls.Add(_editingControl);

        _suppressEndEdit = true;
        _editingControl.Focused = true;
        _suppressEndEdit = false;

        OnCellBeginEdit(new DataGridViewCellEventArgs(col, row));
        Invalidate();
    }

    private Control? CreateEditingControl(DataGridViewColumn column, DataGridViewCell cell)
    {
        switch (column.CellEditType)
        {
            case DataGridViewColumnEditType.TextBox:
            {
                var tb = new TextBox();
                tb.Text = cell.Value?.ToString() ?? "";
                tb.BackColor = BackColor;
                tb.TextChanged += (s, e) =>
                {
                    cell.Value = tb.Text;
                };
                EventHandler? enterHandler = null;
                EventHandler? escapeHandler = null;
                enterHandler = (s, e) =>
                {
                    tb.KeyDown -= escapeHandler;
                    EndEdit(true);
                };
                escapeHandler = (s, e) =>
                {
                    tb.KeyDown -= enterHandler;
                    EndEdit(false);
                };
                tb.KeyDown += (s, e) =>
                {
                    if (e is KeyEventArgs ke)
                    {
                        if (ke.KeyCode == Keys.Enter)
                        {
                            ke.Handled = true;
                            EndEdit(true);
                            Focused = true;
                            NavigateToNextCell();
                        }
                        else if (ke.KeyCode == Keys.Escape)
                        {
                            ke.Handled = true;
                            EndEdit(false);
                        }
                        else if (ke.KeyCode == Keys.Right && tb.SelectionStart >= tb.Text.Length)
                        {
                            ke.Handled = true;
                            EndEdit(true);
                            Focused = true;
                            if (_selectedColumnIndex < _columns.Count - 1)
                            {
                                _selectedColumnIndex++;
                                OnSelectionChanged();
                                Invalidate();
                            }
                        }
                        else if (ke.KeyCode == Keys.Left && tb.SelectionStart <= 0)
                        {
                            ke.Handled = true;
                            EndEdit(true);
                            Focused = true;
                            if (_selectedColumnIndex > 0)
                            {
                                _selectedColumnIndex--;
                                OnSelectionChanged();
                                Invalidate();
                            }
                        }
                    }
                };
                return tb;
            }

            case DataGridViewColumnEditType.ComboBox:
            {
                var cb = new ComboBox();
                cb.BackColor = BackColor;
                if (column.Items != null)
                {
                    foreach (var item in column.Items)
                        cb.Items.Add(item);
                }
                cb.DropDownStyle = column.ComboBoxDropDownStyle;

                // Select the matching item
                if (cell.Value != null)
                {
                    for (int i = 0; i < cb.Items.Count; i++)
                    {
                        if (Equals(cb.Items[i], cell.Value))
                        {
                            cb.SelectedIndex = i;
                            break;
                        }
                    }
                }

                // Value is read from cb.SelectedItem in EndEdit(true), not written on selection
                cb.KeyDown += (s, e) =>
                {
                    if (e is KeyEventArgs ke)
                    {
                        if (ke.KeyCode == Keys.Escape)
                        {
                            ke.Handled = true;
                            EndEdit(false);
                        }
                        else if (ke.KeyCode == Keys.Enter)
                        {
                            ke.Handled = true;
                            EndEdit(true);
                            Focused = true;
                            NavigateToNextCell();
                        }
                        else if (ke.KeyCode == Keys.Right)
                        {
                            ke.Handled = true;
                            EndEdit(true);
                            Focused = true;
                            if (_selectedColumnIndex < _columns.Count - 1)
                            {
                                _selectedColumnIndex++;
                                OnSelectionChanged();
                                Invalidate();
                            }
                        }
                        else if (ke.KeyCode == Keys.Left)
                        {
                            ke.Handled = true;
                            EndEdit(true);
                            Focused = true;
                            if (_selectedColumnIndex > 0)
                            {
                                _selectedColumnIndex--;
                                OnSelectionChanged();
                                Invalidate();
                            }
                        }
                    }
                };
                return cb;
            }

            case DataGridViewColumnEditType.CheckBox:
            {
                bool isTrue = cell.Value != null && (column.TrueValue == null
                    ? (cell.Value is bool b && b)
                    : Equals(cell.Value, column.TrueValue));
                cell.Value = isTrue
                    ? (column.FalseValue ?? false)
                    : (column.TrueValue ?? true);
                NotifyCellValueChanged(_editingColumnIndex, _editingRowIndex, cell.Value);
                OnCellValueChanged(new DataGridViewCellEventArgs(_editingColumnIndex, _editingRowIndex));
                if (_groupedColumnIndices.Count > 0) BuildGroups();
                Invalidate();
                return null; // No persistent editor needed
            }

            case DataGridViewColumnEditType.DateTimePicker:
            {
                var dtp = new DateTimePicker();
                dtp.BackColor = BackColor;
                if (cell.Value is DateTime dt)
                    dtp.Value = dt;
                dtp.Format = column.PickerFormat;
                if (column.PickerCustomFormat != null)
                    dtp.CustomFormat = column.PickerCustomFormat;

                // Value is read from dtp.Value in EndEdit(true), not written here
                dtp.KeyDown += (s, e) =>
                {
                    if (e is KeyEventArgs ke)
                    {
                        if (ke.KeyCode == Keys.Enter)
                        {
                            ke.Handled = true;
                            cell.Value = dtp.Value;
                            NotifyCellValueChanged(_editingColumnIndex, _editingRowIndex, dtp.Value);
                            EndEdit(true);
                            Focused = true;
                            NavigateToNextCell();
                        }
                        else if (ke.KeyCode == Keys.Escape)
                        {
                            ke.Handled = true;
                            EndEdit(false);
                        }
                        else if (ke.KeyCode == Keys.Right && !ke.Handled)
                        {
                            ke.Handled = true;
                            EndEdit(true);
                            Focused = true;
                            if (_selectedColumnIndex < _columns.Count - 1)
                            {
                                _selectedColumnIndex++;
                                OnSelectionChanged();
                                Invalidate();
                            }
                        }
                        else if (ke.KeyCode == Keys.Left && !ke.Handled)
                        {
                            ke.Handled = true;
                            EndEdit(true);
                            Focused = true;
                            if (_selectedColumnIndex > 0)
                            {
                                _selectedColumnIndex--;
                                OnSelectionChanged();
                                Invalidate();
                            }
                        }
                        else if (ke.KeyCode == Keys.Space && !dtp.ShowUpDown)
                        {
                            ke.Handled = true;
                            dtp.OpenDropDown();
                        }
                    }
                };
                // Close dropdown when focus moves away
                dtp.LostFocus += (s, e) => dtp.CloseDropDown();
                return dtp;
            }

            default:
                return null;
        }
    }

    /// <summary>
    /// Ends the current cell edit, optionally committing the value.
    /// </summary>
    /// <param name="commit">If true, the current editor value is committed to the cell; otherwise the original value is restored.</param>
    public void EndEdit(bool commit)
    {
        if (!IsCurrentCellInEditMode) return;

        int row = _editingRowIndex;
        int col = _editingColumnIndex;

        if (commit && row >= 0 && row < _rows.Count && col >= 0 && col < _columns.Count)
        {
            var cell = row < _rows.Count && col < _rows[row].Cells.Count ? _rows[row].Cells[col] : null;
            if (cell != null)
            {
                try
                {
                    var rawValue = GetEditingControlValue();
                    var colInfo = _columns[col];
                    var desiredType = colInfo.ValueType ?? rawValue?.GetType();
                    var parseArgs = new DataGridViewCellParsingEventArgs(col, row, rawValue, desiredType);
                    OnCellParsing(parseArgs);
                    var value = parseArgs.ParsingApplied ? parseArgs.Value : rawValue;
                    cell.Value = value;
                    NotifyCellValueChanged(col, row, value);
                    OnCellValueChanged(new DataGridViewCellEventArgs(col, row));
                    // Rebuild groups after commit (catches non-INotifyPropertyChanged properties)
                    if (_groupedColumnIndices.Count > 0)
                    {
                        var selItem = _selectedRowIndex >= 0 && _selectedRowIndex < _rows.Count
                            ? _rows[_selectedRowIndex].DataBoundItem : null;
                        BuildGroups();
                        if (selItem != null)
                        {
                            int newIdx = FindRowIndexByDataBoundItem(selItem);
                            if (newIdx >= 0) _selectedRowIndex = newIdx;
                        }
                    }
                }
                catch (Exception ex)
                {
                    var errArgs = new DataGridViewDataErrorEventArgs(ex, col, row);
                    OnDataError(errArgs);
                    if (!errArgs.Handled)
                    {
                        var form = FindForm();
                        if (form != null && form.IsProcessingKeyDown)
                            form.SetProcessingKeyDown(false);
                        var errMsg = LangRes.GetString("DataError_InvalidValue");
                        if (errMsg == "DataError_InvalidValue") errMsg = $"The cell value is not valid.{Environment.NewLine}{ex.Message}";
                        var errTitle = LangRes.GetString("DataError_Title");
                        if (errTitle == "DataError_Title") errTitle = "Data Entry Error";
                        MessageBox.Show(errMsg, errTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                    // Restore original value
                    if (_originalCellValue != null)
                        cell.Value = _originalCellValue;
                    commit = false; // prevent cleanup from leaving bad state
                }
            }
        }
        else if (!commit)
        {
            // Restore original value
            if (row >= 0 && row < _rows.Count && col >= 0 && col < _columns.Count)
            {
                var cell = row < _rows.Count && col < _rows[row].Cells.Count ? _rows[row].Cells[col] : null;
                if (cell != null)
                    cell.Value = _originalCellValue;
            }
        }

        CleanupEditingControl();
        OnCellEndEdit(new DataGridViewCellEventArgs(col, row));
        Invalidate();
    }

    private object? GetEditingControlValue()
    {
        if (_editingControl == null) return null;
        switch (_editingControl)
        {
            case TextBox tb: return tb.Text;
            case ComboBox cb: return cb.SelectedItem;
            case DateTimePicker dtp: return dtp.Checked ? dtp.Value : null;
            default: return null;
        }
    }

    private void CleanupEditingControl()
    {
        if (_editingControl != null)
        {
            Controls.Remove(_editingControl);
            _editingControl = null;
        }
        _editingRowIndex = -1;
        _editingColumnIndex = -1;
        _originalCellValue = null;
    }

    private void EnsureRowVisible(int rowIndex)
    {
        int daY = GetDataAreaY(); int dH = Height - daY; int rt = rowIndex * _rowHeight; int rb = rt + _rowHeight;
        if (rt < _vScrollBar.Value) _vScrollBar.Value = rt;
        else if (rb > _vScrollBar.Value + dH) _vScrollBar.Value = rb - dH;
    }

    private int FindRowIndexByDataBoundItem(object? item)
    {
        if (item == null) return -1;
        for (int i = 0; i < _rows.Count; i++)
            if (ReferenceEquals(_rows[i].DataBoundItem, item))
                return i;
        return -1;
    }

    /// <summary>
    /// Rebuilds the row collection from the current <see cref="DataSource"/>.
    /// Unsubscribes from the previous list's change notifications, recreates one row per data item,
    /// subscribes to <see cref="IBindingList.ListChanged"/> notifications when applicable,
    /// synchronizes the selection with a BindingSource's position, rebuilds groups when grouping is active,
    /// and selects the first row when rows and columns exist. Re-entrant calls are suppressed while a
    /// data update is in progress.
    /// </summary>
    protected virtual void OnDataSourceChanged()
    {
        if (_dataSourceUpdating) return;
        _dataSourceUpdating = true;
        try
        {
            if (_previousBindingList != null)
                _previousBindingList.ListChanged -= OnDataSourceListChanged;
            _previousBindingList = null;

            if (_boundBindingSource != null)
            {
                _boundBindingSource.PositionChanged -= OnBoundBindingSourcePositionChanged;
                _boundBindingSource = null;
            }

            _rows.Clear(); ClearSort(); _selectedRowIndex = -1; _selectedColumnIndex = -1;
            if (_dataSource is System.Collections.IEnumerable enumerable && _dataSource is not string) { foreach (var item in enumerable) _rows.Add(CreateRowFromDataItem(item)); }
            if (_dataSource is IBindingList bindingList) { bindingList.ListChanged += OnDataSourceListChanged; _previousBindingList = bindingList; }
            if (_dataSource is BindingSource bs)
            {
                _boundBindingSource = bs;
                bs.PositionChanged += OnBoundBindingSourcePositionChanged;
                if (bs.Position >= 0 && bs.Position < _rows.Count)
                    _selectedRowIndex = bs.Position;
            }
            if (_groupedColumnIndices.Count > 0) BuildGroups();
            if (_rows.Count > 0 && _columns.Count > 0 && _selectedRowIndex < 0) { _selectedRowIndex = 0; _selectedColumnIndex = 0; }
            Invalidate();
        }
        finally { _dataSourceUpdating = false; }
    }

    private void OnBoundBindingSourcePositionChanged(object? sender, EventArgs e)
    {
        if (_dataSourceUpdating || _boundBindingSource == null) return;
        int pos = _boundBindingSource.Position;
        if (pos < 0 || pos >= _rows.Count) return;
        if (_selectedRowIndex == pos) return;
        _dataSourceUpdating = true;
        try
        {
            _selectedRowIndex = pos;
            if (_selectedColumnIndex < 0) _selectedColumnIndex = 0;
            EnsureRowVisible(pos);
            Invalidate();
        }
        finally { _dataSourceUpdating = false; }
    }

    /// <summary>
    /// Creates a grid row bound to the specified data item. One cell is created per column, and each cell's
    /// value is read from the item's property named by the column's <c>DataPropertyName</c> using reflection.
    /// </summary>
    /// <param name="item">The data item to bind to the new row, or null to create a row of empty cells.</param>
    /// <returns>A new <see cref="DataGridViewRow"/> whose <see cref="DataGridViewRow.DataBoundItem"/> is the data item.</returns>
    protected DataGridViewRow CreateRowFromDataItem(object? item)
    {
        var row = new DataGridViewRow { DataBoundItem = item };
        for (int c = 0; c < _columns.Count; c++)
        {
            object? v = null;
            if (item != null && !string.IsNullOrEmpty(_columns[c].DataPropertyName))
            {
                var p = ReflectionPropertyDescriptor.GetProperty(item, _columns[c].DataPropertyName);
                if (p != null) v = p.GetValue(item);
            }
            row.Cells.Add(CreateCell(v));
        }
        return row;
    }

    /// <summary>
    /// Applies a list change notification from the bound data source to the grid's rows.
    /// ItemAdded appends a row for the new item, ItemDeleted removes rows whose bound item is no longer in the
    /// list, ItemChanged refreshes the cells of the affected row, and Reset rebuilds all rows from the list.
    /// Groups and sorting are re-applied as needed, and the selection is preserved or adjusted accordingly.
    /// </summary>
    /// <param name="sender">The source of the list change event.</param>
    /// <param name="e">The <see cref="ListChangedEventArgs"/> describing the change.</param>
    protected virtual void OnDataSourceListChanged(object? sender, ListChangedEventArgs e)
    {
        if (_dataSource is not IBindingList bl) return;
        bool g = _groupedColumnIndices.Count > 0;
        switch (e.ListChangedType)
        {
            case ListChangedType.ItemAdded:
                if (e.NewIndex >= 0 && e.NewIndex <= bl.Count)
                {
                    var item = bl[e.NewIndex];
                    _rows.Add(CreateRowFromDataItem(item));
                    if (g) BuildGroups(); else if (_sortColumnIndex >= 0) SortRows(); Invalidate();
                }
                break;
            case ListChangedType.ItemDeleted:
                if (e.NewIndex >= 0)
                {
                    var remaining = new HashSet<object>();
                    foreach (var item in bl)
                        if (item != null) remaining.Add(item);
                    // Collect rows whose DataBoundItem is no longer in the BindingList
                    var deadRows = new List<DataGridViewRow>();
                    for (int i = 0; i < _rows.Count; i++)
                    {
                        var di = _rows[i].DataBoundItem;
                        if (di != null && !remaining.Contains(di))
                            deadRows.Add(_rows[i]);
                    }
                    foreach (var r in deadRows)
                        _rows.Remove(r);
                    if (_selectedRowIndex >= _rows.Count) _selectedRowIndex = Math.Max(0, _rows.Count - 1);
                    if (g) BuildGroups(); else if (_sortColumnIndex >= 0) SortRows(); Invalidate();
                }
                break;
            case ListChangedType.ItemChanged:
                if (e.NewIndex >= 0 && e.NewIndex < bl.Count)
                {
                    var item = bl[e.NewIndex];
                    // Find the row by DataBoundItem identity (BindingList indices may not match _rows after sorting)
                    var selItem = _selectedRowIndex >= 0 && _selectedRowIndex < _rows.Count
                        ? _rows[_selectedRowIndex].DataBoundItem : null;
                    int gridIdx = FindRowIndexByDataBoundItem(item);
                    if (gridIdx >= 0)
                    {
                        _rows[gridIdx].DataBoundItem = item;
                        if (!string.IsNullOrEmpty(_columns[0].DataPropertyName))
                        {
                            var ur = CreateRowFromDataItem(item);
                            _rows[gridIdx].Cells.Clear();
                            foreach (var c in ur.Cells) _rows[gridIdx].Cells.Add(c);
                        }
                        if (g) BuildGroups(); else if (_sortColumnIndex >= 0) SortRows(); Invalidate();
                        // Restore selected row after rebuild
                        if (selItem != null)
                        {
                            int newIdx = FindRowIndexByDataBoundItem(selItem);
                            if (newIdx >= 0) _selectedRowIndex = newIdx;
                        }
                    }
                }
                break;
            case ListChangedType.Reset:
                _rows.Clear(); foreach (var item in bl) _rows.Add(CreateRowFromDataItem(item));
                if (g) BuildGroups(); else if (_sortColumnIndex >= 0) SortRows();
                _selectedRowIndex = _rows.Count > 0 ? 0 : -1; Invalidate();
                break;
        }
    }

    /// <summary>
    /// Writes a changed cell value back to the underlying data item when the grid is bound to an
    /// <see cref="IBindingList"/> and the column has a <c>DataPropertyName</c>. The value is converted to
    /// the property's type; empty strings for non-string properties are converted to <see cref="DBNull"/>.
    /// No-op while a data source update is in progress.
    /// </summary>
    /// <param name="columnIndex">The zero-based index of the column whose value changed.</param>
    /// <param name="rowIndex">The zero-based index of the row containing the changed cell.</param>
    /// <param name="newValue">The new cell value to write back to the data item.</param>
    internal void NotifyCellValueChanged(int columnIndex, int rowIndex, object? newValue)
    {
        if (_dataSourceUpdating) return;
        if (_dataSource is IBindingList && rowIndex >= 0 && rowIndex < _rows.Count)
        {
            var row = _rows[rowIndex]; var di = row.DataBoundItem;
            if (di != null && columnIndex >= 0 && columnIndex < _columns.Count)
            {
                var cd = _columns[columnIndex];
                if (!string.IsNullOrEmpty(cd.DataPropertyName))
                {
                    var p = ReflectionPropertyDescriptor.GetProperty(di, cd.DataPropertyName);
                    if (p != null && p.CanWrite)
                    {
                        var convertedValue = ConvertValueToType(newValue, p.PropertyType);
                        if (convertedValue is string { Length: 0 } && p.PropertyType != typeof(string))
                            convertedValue = DBNull.Value;
                        p.SetValue(di, convertedValue);
                    }
                }
            }
        }
    }

    private static object? ConvertValueToType(object? value, Type targetType)
    {
        if (value == null || targetType == null || value.GetType() == targetType)
            return value;

        try
        {
            if (targetType == typeof(string))
                return value?.ToString();
            if (targetType == typeof(int))
                return Convert.ToInt32(value);
            if (targetType == typeof(long))
                return Convert.ToInt64(value);
            if (targetType == typeof(short))
                return Convert.ToInt16(value);
            if (targetType == typeof(float))
                return Convert.ToSingle(value);
            if (targetType == typeof(double))
                return Convert.ToDouble(value);
            if (targetType == typeof(decimal))
                return Convert.ToDecimal(value);
            if (targetType == typeof(bool))
                return Convert.ToBoolean(value);
            if (targetType == typeof(DateTime))
                return Convert.ToDateTime(value);
            return Convert.ChangeType(value, targetType);
        }
        catch
        {
            return value;
        }
    }

    private DataGridViewCell CreateCell(object? value) { var cell = new DataGridViewCell { Value = value }; cell.OnValueChanged = Invalidate; return cell; }

    /// <summary>
    /// Adds a new row to the grid with one cell per column.
    /// </summary>
    /// <param name="values">
    /// Optional cell values assigned in column order. Columns without a corresponding value receive an empty string.
    /// </param>
    public void AddRow(params object[] values)
    {
        var row = new DataGridViewRow();
        for (int i = 0; i < _columns.Count; i++) row.Cells.Add(CreateCell(i < values.Length ? values[i] : ""));
        _rows.Add(row);
        if (_groupedColumnIndices.Count > 0) BuildGroups();
        Invalidate();
    }

    /// <summary>
    /// Removes all rows, clears sorting, resets the group tree, and clears the selection, then repaints the grid.
    /// </summary>
    public void Clear() { _rows.Clear(); ClearSort(); _groupRoots.Clear(); _allGroups.Clear(); _selectedRowIndex = -1; _selectedColumnIndex = -1; Invalidate(); }

    /// <summary>
    /// Resets the sort state: clears the primary and secondary sort column indices and resets every column's
    /// <c>SortOrder</c> to <see cref="SortOrder.None"/>. The grid is not repainted by this method.
    /// </summary>
    public void ClearSort() { _sortColumnIndex = -1; _secondarySortColumnIndex = -1; for (int i = 0; i < _columns.Count; i++) _columns[i].SortOrder = SortOrder.None; }

    private void ClearSortColumns() { for (int i = 0; i < _columns.Count; i++) _columns[i].SortOrder = SortOrder.None; }

    private void SortRows()
    {
        if (_sortColumnIndex < 0 || _sortColumnIndex >= _columns.Count) return;
        int ci = _sortColumnIndex; bool asc = _sortAscending;
        _rows.Sort((a, b) => { var va = ci < a.Cells.Count ? a.Cells[ci]?.Value : null; var vb = ci < b.Cells.Count ? b.Cells[ci]?.Value : null; int r = CompareCellValues(va, vb); return asc ? r : -r; });
    }

    private static int CompareCellValues(object? a, object? b)
    {
        if (a == null && b == null) return 0; if (a == null) return -1; if (b == null) return 1;
        if (a is IComparable ca && b is IComparable cb) { try { return ca.CompareTo(cb); } catch { } }
        return string.Compare(a.ToString(), b.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Gets the text placed on the clipboard by <see cref="Copy"/>, which is the string representation
    /// of <see cref="SelectedValue"/>.
    /// </summary>
    /// <returns>The selected cell value as a string, or null when no value is selected.</returns>
    protected string? GetClipboardValue() => SelectedValue?.ToString();
    /// <summary>
    /// Copies the selected cell value to the system clipboard.
    /// Does nothing when the selected value is null or empty.
    /// </summary>
    public void Copy() { var v = GetClipboardValue(); if (!string.IsNullOrEmpty(v)) Core.Clipboard.SetText(v); }

    /// <summary>
    /// Sorts the rows by the grouped columns and rebuilds the group tree from the grouped column indices.
    /// Each group's header text, font, and colors are finalized by raising <see cref="GroupHeaderFormatting"/>,
    /// collapsed states from the previous tree are preserved, and the secondary sort is re-applied within groups.
    /// </summary>
    protected void BuildGroups()
    {
        // Preserve collapsed state across rebuild
        var collapsedState = new Dictionary<string, bool>();
        foreach (var g in _allGroups)
        {
            string key = $"{g.ColumnIndex}_{g.Level}_{g.Key?.ToString() ?? "\0"}";
            collapsedState[key] = g.IsCollapsed;
        }
        _groupRoots.Clear(); _allGroups.Clear();
        if (_groupedColumnIndices.Count == 0 || _rows.Count == 0) return;
        _rows.Sort((a, b) =>
        {
            for (int i = 0; i < _groupedColumnIndices.Count; i++)
            {
                int ci = _groupedColumnIndices[i];
                var va = ci < a.Cells.Count ? a.Cells[ci]?.Value : null;
                var vb = ci < b.Cells.Count ? b.Cells[ci]?.Value : null;
                int r = CompareCellValues(va, vb); if (r != 0) return r;
            }
            return 0;
        });
        int ri = 0;
        while (ri < _rows.Count)
        {
            DataGridViewGroup? cur = null;
            List<DataGridViewGroup> level = _groupRoots;
            for (int lv = 0; lv < _groupedColumnIndices.Count; lv++)
            {
                int ci = _groupedColumnIndices[lv];
                var cv = ci < _rows[ri].Cells.Count ? _rows[ri].Cells[ci]?.Value : null;
                DataGridViewGroup? match = null;
                foreach (var g in level) { if (g.ColumnIndex == ci && CompareCellValues(g.Key, cv) == 0) { match = g; break; } }
                if (match == null) { match = new DataGridViewGroup(ci, lv, cv, cur); _allGroups.Add(match); level.Add(match); }
                cur = match;
                level = (List<DataGridViewGroup>)match.ChildGroups;
            }
            while (ri < _rows.Count)
            {
                bool ok = true; var tg = cur; int tr = ri;
                for (int lv = _groupedColumnIndices.Count - 1; lv >= 0; lv--)
                {
                    if (tg == null) break;
                    int ci = _groupedColumnIndices[lv]; var cv = ci < _rows[tr].Cells.Count ? _rows[tr].Cells[ci]?.Value : null;
                    if (CompareCellValues(tg.Key, cv) != 0) { ok = false; break; }
                    tg = tg.Parent;
                }
                if (!ok) break;
                cur?.AddRowIndex(ri);
                ri++;
            }
        }
        foreach (var g in _allGroups)
        {
            int ci = g.ColumnIndex; string fv = FormatCellValue(g.Key, _columns[ci].FormatString);
            string def = $"{_columns[ci].HeaderText} : {fv}";
            var args = new DataGridViewGroupHeaderFormattingEventArgs(ci, g.Level, g.Key, g.TotalRowCount, def);
            OnGroupHeaderFormatting(args);
            g.CustomHeaderText = args.HeaderText; g.CustomFont = args.Font; g.CustomForeColor = args.ForeColor; g.CustomBackColor = args.BackColor; g.CustomTextAlign = args.TextAlign;
        }
        // Restore collapsed state
        foreach (var g in _allGroups)
        {
            string key = $"{g.ColumnIndex}_{g.Level}_{g.Key?.ToString() ?? "\0"}";
            if (collapsedState.TryGetValue(key, out bool collapsed))
                g.IsCollapsed = collapsed;
        }
        if (_secondarySortColumnIndex >= 0) SortRowsWithinGroups();
    }

    /// <summary>
    /// Sorts the rows within each existing group by the secondary sort column and direction.
    /// Does nothing when no secondary sort column is set.
    /// </summary>
    protected void SortRowsWithinGroups()
    {
        if (_secondarySortColumnIndex < 0) return;
        int sc = _secondarySortColumnIndex; bool asc = _secondarySortAscending;
        foreach (var g in _allGroups) { if (g.RowIndices.Count > 0) g.SortRowIndices((a, b) => { var va = _rows[a].Cells.Count > sc ? _rows[a].Cells[sc]?.Value : null; var vb = _rows[b].Cells.Count > sc ? _rows[b].Cells[sc]?.Value : null; int r = CompareCellValues(va, vb); return asc ? r : -r; }); }
    }

    private int CalculateTreeContentHeight(IReadOnlyList<DataGridViewGroup> groups) { int h = 0; foreach (var g in groups) h += GroupSubtreeHeight(g); return h; }

    private int GroupSubtreeHeight(DataGridViewGroup group)
    {
        int h = _groupHeaderHeight;
        if (!group.IsCollapsed) { if (group.ChildGroups.Count > 0) { foreach (var c in group.ChildGroups) h += GroupSubtreeHeight(c); } else h += group.RowIndices.Count * _rowHeight; }
        return h;
    }

    private (DataGridViewGroup? group, int rowIndex) HitTestGroupTree(IReadOnlyList<DataGridViewGroup> groups, int cy)
    {
        foreach (var g in groups)
        {
            if (cy < _groupHeaderHeight) return (g, -1);
            cy -= _groupHeaderHeight;
            if (!g.IsCollapsed)
            {
                if (g.ChildGroups.Count > 0)
                {
                    var r = HitTestGroupTree(g.ChildGroups, cy);
                    if (r.group != null) return r;
                    cy -= GroupSubtreeHeight(g) - _groupHeaderHeight;
                }
                else { int ri = cy / _rowHeight; if (ri < g.RowIndices.Count) return (g, ri); cy -= g.RowIndices.Count * _rowHeight; }
            }
            else cy -= GroupSubtreeHeight(g) - _groupHeaderHeight;
        }
        return (null, -1);
    }

    private int GetColumnIndexAtX(int x)
    {
        int rhw = _rowHeadersVisible ? 40 : 0; int cx = rhw - _horizontalScrollOffset;
        for (int i = 0; i < _columns.Count; i++) { int cw = _columns[i].Width; if (x >= cx && x < cx + cw) return i; cx += cw; }
        return -1;
    }

    private int GetDividerColumnIndex(int x)
    {
        int rhw = _rowHeadersVisible ? 40 : 0; int cx = rhw - _horizontalScrollOffset;
        for (int i = 0; i < _columns.Count; i++) { cx += _columns[i].Width; if (Math.Abs(x - cx) <= DividerThreshold) return i; }
        return -1;
    }

    private static string TruncateText(string text, Font font, float zoom, DataGridViewContentAlignment alignment, float maxW)
    {
        if (string.IsNullOrEmpty(text) || zoom <= 0f) return text;
        int mp = (int)(maxW * zoom);
        int tw = CoordinateTransform.MeasureText(text, font, zoom).width;
        if (tw <= mp) return text;
        const string dots = "...";
        int dw = CoordinateTransform.MeasureText(dots, font, zoom).width;
        int av = mp - dw;
        if (av <= 0) return dots;
        if (alignment == DataGridViewContentAlignment.Right) { for (int i = text.Length - 1; i >= 0; i--) { var sub = text.Substring(i); if (CoordinateTransform.MeasureText(sub, font, zoom).width <= av) return dots + sub; } return dots; }
        else { for (int i = 1; i <= text.Length; i++) { var sub = text.Substring(0, i); if (CoordinateTransform.MeasureText(sub, font, zoom).width > av) return text.Substring(0, i - 1) + dots; } return text + dots; }
    }

    private void NavigateToNextCell()
    {
        if (_selectedColumnIndex < _columns.Count - 1)
        {
            _selectedColumnIndex++;
        }
        else if (_selectedRowIndex < _rows.Count - 1)
        {
            _selectedRowIndex++;
            _selectedColumnIndex = 0;
            EnsureRowVisible(_selectedRowIndex);
        }
        OnSelectionChanged();
        Invalidate();
    }

    private void RenderCurrentCellFocus(Graphics g, Theme theme, int daY, int rhw, int dw)
    {
        if (_selectedRowIndex < 0 || _selectedRowIndex >= _rows.Count ||
            _selectedColumnIndex < 0 || _selectedColumnIndex >= _columns.Count)
            return;

        int gbH = _showGroupingBar ? _groupingBarHeight : 0;
        int hH = _columnHeadersVisible ? _rowHeight : 0;

        int x = rhw - _horizontalScrollOffset;
        for (int c = 0; c < _selectedColumnIndex; c++)
            x += _columns[c].Width;

        int y;
        if (_groupedColumnIndices.Count > 0)
            y = GetRowYInGroupedMode(_selectedRowIndex);
        else
            y = daY + _selectedRowIndex * _rowHeight - _vScrollBar.Value;

        // Only draw if visible
        if (x + _columns[_selectedColumnIndex].Width > rhw && x < rhw + dw &&
            y + _rowHeight > daY && y < daY + daY + (Height - daY))
        {
            int dx = Math.Max(x, rhw);
            int dy = Math.Max(y, daY);
            int cw = _columns[_selectedColumnIndex].Width;
            int adjX1 = dx;
            int adjX2 = Math.Min(x + cw, rhw + dw);
            int adjY1 = dy;
            int adjY2 = Math.Min(y + _rowHeight, Height);

            var focusColor = theme.FocusIndicator;
            g.DrawRectangle(focusColor, adjX1, adjY1, adjX2 - adjX1, adjY2 - adjY1, theme.ControlBorderWidth);
        }
    }

    private static string FormatCellValue(object? value, string? formatString)
    {
        if (value == null) return "";
        if (formatString != null) { try { return string.Format($"{{0:{formatString}}}", value); } catch { } }
        return value.ToString() ?? "";
    }

    private static float GetAlignedX(string text, Font font, float zoom, DataGridViewContentAlignment alignment, float cx, float cw, int pad)
    {
        if (alignment == DataGridViewContentAlignment.Left || string.IsNullOrEmpty(text)) return cx + pad;
        float tw = CoordinateTransform.MeasureText(text, font, zoom).width / Math.Max(zoom, 0.001f);
        return alignment switch { DataGridViewContentAlignment.Center => cx + (cw - tw) / 2f, DataGridViewContentAlignment.Right => cx + cw - tw - pad, _ => cx + pad };
    }

    private static void RenderCheckBoxCell(Graphics g, Theme theme, bool isChecked, int cellX, int cellY, int cellWidth, int cellHeight)
    {
        int cbSize = Math.Min(15, Math.Min(cellWidth, cellHeight) - 2);
        if (cbSize < 8) return;
        int cbX = cellX + (cellWidth - cbSize) / 2;
        int cbY = cellY + (cellHeight - cbSize) / 2;

        g.FillRectangle(theme.CheckboxBackground, cbX, cbY, cbSize, cbSize);
        g.DrawRectangle(theme.CheckboxBorder, cbX, cbY, cbSize, cbSize, 1);

        if (isChecked)
        {
            float pad = cbSize * 0.2f;
            float t = pad;
            float b = cbSize - pad;
            g.DrawLine(theme.CheckboxCheck, cbX + t, cbY + b * 0.55f, cbX + cbSize * 0.42f, cbY + b * 0.78f, Math.Max(1, cbSize / 6));
            g.DrawLine(theme.CheckboxCheck, cbX + cbSize * 0.42f, cbY + b * 0.78f, cbX + cbSize - t, cbY + t, Math.Max(1, cbSize / 6));
        }
    }

    private void TrackButtonHover(int mouseX, int mouseY)
    {
        int gbH = _showGroupingBar ? _groupingBarHeight : 0;
        int hH = _columnHeadersVisible ? _rowHeight : 0;
        int daY = gbH + hH;
        int rhw = _rowHeadersVisible ? 40 : 0;
        int tch = GetTotalContentHeight();
        int dH = Height - daY;
        bool needVS = tch > dH;
        int sbw = needVS ? 16 : 0;

        if (mouseY < daY || mouseY >= Height || mouseX < rhw || mouseX >= Width - sbw)
        {
            ClearButtonHover();
            return;
        }

        int col = GetColumnIndexAtX(mouseX);
        if (col < 0 || col >= _columns.Count || _columns[col].CellEditType != DataGridViewColumnEditType.Button)
        {
            ClearButtonHover();
            return;
        }

        int row;
        if (_groupedColumnIndices.Count > 0)
        {
            var hit = HitTestGroupTree(_groupRoots, mouseY - daY + _vScrollBar.Value);
            if (hit.group == null || hit.rowIndex < 0 || hit.rowIndex >= hit.group.RowIndices.Count)
            {
                ClearButtonHover();
                return;
            }
            row = hit.group.RowIndices[hit.rowIndex];
        }
        else
        {
            row = (mouseY - daY + _vScrollBar.Value) / _rowHeight;
            if (row < 0 || row >= _rows.Count)
            {
                ClearButtonHover();
                return;
            }
        }

        if (_hotButtonRow != row || _hotButtonCol != col)
        {
            _hotButtonRow = row;
            _hotButtonCol = col;
            Invalidate();
        }
    }

    private void ClearButtonHover()
    {
        if (_hotButtonRow >= 0 || _hotButtonCol >= 0)
        {
            _hotButtonRow = -1;
            _hotButtonCol = -1;
            Invalidate();
        }
    }

    private void RenderButtonCell(Graphics g, Theme theme, string text, IGraphicsImage? icon, int cellX, int cellY, int cellWidth, int cellHeight, float zoom, Font font, int row, int col)
    {
        int margin = 3;
        int btnX = cellX + margin;
        int btnY = cellY + margin;
        int btnW = cellWidth - margin * 2;
        int btnH = cellHeight - margin * 2;
        if (btnW < 10 || btnH < 10) return;

        bool isHovered = _hotButtonRow == row && _hotButtonCol == col;
        bool isPressed = _pressedButtonRow == row && _pressedButtonCol == col;

        Color bg;
        if (isPressed)
            bg = theme.ButtonPressedBackground;
        else if (isHovered)
            bg = theme.ButtonHoverBackground;
        else
            bg = theme.ControlBackground;

        g.FillRectangle(bg, btnX, btnY, btnW, btnH);
        g.DrawRectangle(theme.ButtonBorder, btnX, btnY, btnW, btnH, 1);

        int textX = btnX + 6;
        int iconSize = Math.Min(btnH - 4, 16);
        int textY = btnY + (int)CoordinateTransform.CenterVertically(0, btnH, font, zoom);

        if (icon != null)
        {
            int iconY = btnY + (btnH - iconSize) / 2;
            g.DrawImage(icon, textX, iconY, iconSize, iconSize);
            textX += iconSize + 4;
        }

        int maxTextW = btnW - (textX - btnX) - 4;
        if (maxTextW > 0 && !string.IsNullOrEmpty(text))
        {
            string display = text;
            var size = g.MeasureString(display, font);
            if (size.width > maxTextW)
            {
                for (int i = text.Length; i > 0; i--)
                {
                    var sub = text.Substring(0, i) + "...";
                    if (g.MeasureString(sub, font).width <= maxTextW)
                    { display = sub; break; }
                }
            }
            g.DrawString(display, font, theme.ControlText, textX, textY);
        }
    }
}

/// <summary>
/// Provides the scroll bar services (<see cref="IScrollBarContext"/> implementation) used by the grid's
/// vertical scroll bar: zoom level, invalidation, and mouse capture, all forwarded to the owning
/// <see cref="DataGridView"/>.
/// </summary>
internal sealed class ScrollBarContext : IScrollBarContext
{
    private readonly DataGridView _owner;
    /// <summary>
    /// Initializes a new instance of the <see cref="ScrollBarContext"/> class for the specified owner.
    /// </summary>
    /// <param name="owner">The grid that owns the scroll bar.</param>
    public ScrollBarContext(DataGridView owner) => _owner = owner;
    /// <summary>
    /// Gets the effective zoom level of the owning grid.
    /// </summary>
    public float Zoom => _owner.EffectiveZoom;
    /// <summary>
    /// Invalidates the owning grid so that it repaints.
    /// </summary>
    public void Invalidate() => _owner.Invalidate();
    /// <summary>
    /// Sets or clears mouse capture on the owning grid.
    /// </summary>
    /// <param name="capture">true to capture the mouse; false to release the capture.</param>
    public void CaptureMouse(bool capture) => _owner.CapturingMouse = capture;
}

/// <summary>
/// Specifies how selection is performed within a <see cref="DataGridView"/>.
/// </summary>
public enum DataGridViewSelectionMode
{
    RowHeaderSelect, ColumnHeaderSelect, FullRowSelect, FullColumnSelect, CellSelect
}

/// <summary>
/// Specifies how cell editing is triggered in a <see cref="DataGridView"/>.
/// </summary>
public enum DataGridViewEditMode
{
    /// <summary>
    /// Editing starts when the cell receives focus (via click or keyboard navigation).
    /// </summary>
    EditOnEnter,

    /// <summary>
    /// Editing starts when the F2 key is pressed or when a printable character is typed.
    /// </summary>
    EditOnF2,

    /// <summary>
    /// Editing only starts when <see cref="DataGridView.BeginEdit"/> is called programmatically.
    /// </summary>
    EditProgrammatically,
}
