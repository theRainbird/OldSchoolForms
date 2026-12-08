using OldSchoolForms.Ui.Core;
using OldSchoolForms.Ui.Design;
using OldSchoolForms.Ui.Resources;
using OldSchoolForms.Ui.Theming;
using Graphics = OldSchoolForms.Ui.Rendering.Graphics;

namespace OldSchoolForms.Ui.Controls.Advanced;

/// <summary>
/// A control that displays tab pages that can be selected by the user.
/// </summary>
[ToolboxIcon("OldSchoolForms.Ui.Resources.Icons.Controls.ctrl_tabcontrol.svg")]
public class TabControl : ContainerControl
{
    private readonly List<TabPage> _tabPages = new();
    private int _selectedIndex = 0;
    private int _tabHeight = 24;

    private const int OverflowButtonWidth = 17;
    private const int CloseButtonHitWidth = 18;
    private const int CloseHoverSize = 16;
    private const float CloseGlyphArm = 4.5f;
    private const float CloseGlyphThickness = 1.5f;
    private const int CloseRightInset = 2;
    private int _hoveredCloseTab = -1;
    private bool _tabsClosable;
    private bool _showOverflowButton;
    private bool _overflowDroppedDown;
    private int _overflowHoveredIndex = -1;
    private int _overflowScrollOffset;
    private int _overflowDropDownHeight = 160;
    private int _lastVisibleCount;
    private int _firstVisibleTab;
    private readonly ScrollBarEngine _overflowScrollBar = new();
    private OverflowScrollBarContext? _overflowScrollBarContext;

    private OverflowScrollBarContext OverflowScrollBarCtx => _overflowScrollBarContext ??= new OverflowScrollBarContext(this);

    private int TabHeaderHeight => _tabHeight + 2;

    /// <summary>
    /// Returns the tab header height as the render offset applied to child controls.
    /// </summary>
    /// <returns>The offset for child rendering.</returns>
    protected internal override Point GetChildRenderOffset() => new Point(0, TabHeaderHeight);

    /// <summary>
    /// Initializes a new instance of TabControl.
    /// </summary>
    public TabControl()
    {
        Size = new Size(400, 300);
        _backColor = ThemeManager.CurrentTheme.ControlBackground;
        TabStop = true;
    }

    /// <summary>
    /// Called when the theme changes. Updates tabcontrol-specific colors.
    /// </summary>
    /// <param name="newTheme">The new theme that was activated.</param>
    public override void OnThemeChanged(Theme newTheme)
    {
        if (!_backColorSet)
            _backColor = newTheme.ControlBackground;
        if (!_foreColorSet)
            _foreColor = newTheme.ControlText;
        Invalidate();
    }

    /// <summary>
    /// Gets the tab page at the given index.
    /// </summary>
    /// <param name="index">The zero-based index of the tab page.</param>
    /// <returns>The tab page at the index.</returns>
    /// <exception cref="System.IndexOutOfRangeException">Thrown when the index is out of range.</exception>
    public TabPage this[int index] => _tabPages[index];

    /// <summary>
    /// Gets the collection of tab pages.
    /// </summary>
    [EditorButton]
    public List<TabPage> TabPages => _tabPages;

    /// <summary>
    /// Adds a tab page to the collection, keeping the tab pages and the internal
    /// control collection in sync.
    /// </summary>
    /// <param name="page">The tab page to add.</param>
    public void AddTabPage(TabPage page)
    {
        if (page == null) throw new System.ArgumentNullException(nameof(page));
        if (_tabPages.Contains(page)) return;

        page.TabStop = false;
        _tabPages.Add(page);
        Controls.Add(page);
        _hoveredCloseTab = -1;
        Invalidate();
    }

    /// <summary>
    /// Removes a tab page from the collection, keeping the tab pages and the internal
    /// control collection in sync.
    /// </summary>
    /// <param name="page">The tab page to remove.</param>
    /// <returns>True if the page was removed; otherwise false.</returns>
    public bool RemoveTabPage(TabPage page)
    {
        if (!_tabPages.Remove(page))
            return false;

        Controls.Remove(page);
        if (_selectedIndex >= _tabPages.Count)
            _selectedIndex = Math.Max(0, _tabPages.Count - 1);
        _hoveredCloseTab = -1;
        Invalidate();
        return true;
    }

    /// <summary>
    /// Removes the tab page at the given index, keeping the tab pages and the internal
    /// control collection in sync.
    /// </summary>
    /// <param name="index">The zero-based index of the tab page to remove.</param>
    public void RemoveAt(int index)
    {
        if (index < 0 || index >= _tabPages.Count)
            return;

        var page = _tabPages[index];
        _tabPages.RemoveAt(index);
        Controls.Remove(page);
        if (_selectedIndex >= _tabPages.Count)
            _selectedIndex = Math.Max(0, _tabPages.Count - 1);
        _hoveredCloseTab = -1;
        Invalidate();
    }

    /// <summary>
    /// Inserts a tab page at the given index, keeping the tab pages and the internal
    /// control collection in sync.
    /// </summary>
    /// <param name="index">The zero-based index at which to insert.</param>
    /// <param name="page">The tab page to insert.</param>
    public void Insert(int index, TabPage page)
    {
        if (page == null) throw new System.ArgumentNullException(nameof(page));
        if (_tabPages.Contains(page)) return;
        if (index < 0 || index > _tabPages.Count)
            return;

        page.TabStop = false;
        _tabPages.Insert(index, page);
        Controls.Insert(index, page);
        if (_selectedIndex >= index)
            _selectedIndex++;
        _hoveredCloseTab = -1;
        Invalidate();
    }

    /// <summary>
    /// Arranges tab pages to fill the content area below the tab headers.
    /// Ensures each page has its Parent set so FindForm/EffectiveZoom work correctly.
    /// </summary>
    protected override void OnLayout()
    {
        var tabHeaderHeight = TabHeaderHeight;
        foreach (var page in _tabPages)
        {
            if (page.Parent == null)
                page.Parent = this;
            page.Bounds = new Rectangle(0, 0, Width, Math.Max(0, Height - tabHeaderHeight));
        }
        base.OnLayout();
    }

    /// <summary>
    /// Gets or sets the index of the selected tab page.
    /// </summary>
    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            if (value >= 0 && value < _tabPages.Count && _selectedIndex != value)
            {
                _selectedIndex = value;
                OnSelectedIndexChanged();
                Invalidate();
            }
        }
    }

    /// <summary>
    /// Gets the selected tab page.
    /// </summary>
    public TabPage? SelectedTab => _selectedIndex >= 0 && _selectedIndex < _tabPages.Count
        ? _tabPages[_selectedIndex]
        : null;

    /// <summary>
    /// Gets whether the overflow dropdown is currently displayed.
    /// The designer adapter uses this to track design-mode interaction state.
    /// </summary>
    public bool OverflowDroppedDown => _overflowDroppedDown;

    /// <summary>
    /// Occurs when the user clicks the close (X) button of a tab. The tab is not
    /// removed automatically; the subscriber decides how to close the page
    /// (e.g. unloading the owning module before removal).
    /// </summary>
    public event EventHandler<TabPage>? TabCloseRequested;

    /// <summary>
    /// Computes the hit rectangle of the close button of the tab at the given index,
    /// based on the supplied layout arrays.
    /// </summary>
    /// <param name="tabIndex">The zero-based index of the tab.</param>
    /// <param name="tabPositions">The tab x positions from <see cref="CalculateTabLayout"/>.</param>
    /// <param name="tabWidths">The tab widths from <see cref="CalculateTabLayout"/>.</param>
    /// <returns>The close button hit rectangle in TabControl coordinates.</returns>
    private Rectangle GetCloseButtonBounds(int tabIndex, int[] tabPositions, int[] tabWidths)
    {
        var x = tabPositions[tabIndex] + tabWidths[tabIndex] - CloseButtonHitWidth;
        return new Rectangle(x, 0, CloseButtonHitWidth, TabHeaderHeight);
    }

    /// <summary>
    /// Gets the current bounds of the close button of the tab at the given index,
    /// in TabControl coordinates.
    /// </summary>
    /// <param name="tabIndex">The zero-based index of the tab.</param>
    /// <returns>The close button bounds.</returns>
    /// <exception cref="System.IndexOutOfRangeException">Thrown when the index is out of range.</exception>
    public Rectangle GetTabCloseButtonBounds(int tabIndex)
    {
        var (positions, widths, _) = CalculateTabLayout();
        return GetCloseButtonBounds(tabIndex, positions, widths);
    }

    /// <summary>
    /// Tests whether the given point hits the close button of a visible tab.
    /// </summary>
    /// <param name="point">The point to test, in TabControl coordinates.</param>
    /// <param name="tabIndex">The index of the tab whose close button was hit, or -1.</param>
    /// <returns><see langword="true"/> if the point is over a tab's close button.</returns>
    private bool TryHitCloseButton(Point point, out int tabIndex)
    {
        tabIndex = -1;
        if (!TabsClosable || _tabPages.Count == 0)
            return false;

        var (tabPositions, tabWidths, visibleCount) = CalculateTabLayout();
        for (int i = _firstVisibleTab; i < _firstVisibleTab + visibleCount; i++)
        {
            if (i < 0 || i >= tabPositions.Length)
                continue;
            if (GetCloseButtonBounds(i, tabPositions, tabWidths).Contains(point))
            {
                tabIndex = i;
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Tests whether the specified point lies within the tab header band of this control.
    /// </summary>
    /// <param name="point">The point to test, in TabControl coordinates.</param>
    /// <param name="tabIndex">The zero-based index of the clicked tab page, or -1 if the point
    /// is over the overflow button or a gap between visible tabs.</param>
    /// <returns>true if the point is within the tab header band; otherwise false.</returns>
    public bool TryHitTabHeaderAreaPublic(Point point, out int tabIndex)
        => TryHitTabHeaderArea(point, out tabIndex);

    internal bool TryHitTabHeaderArea(Point point, out int tabIndex)
    {
        tabIndex = -1;
        if (point.Y < 0 || point.Y >= TabHeaderHeight || point.X < 0 || point.X >= Width)
            return false;
        if (_tabPages.Count == 0)
            return true;

        var (tabPositions, tabWidths, _) = CalculateTabLayout();
        for (int i = _firstVisibleTab; i < _firstVisibleTab + _lastVisibleCount; i++)
        {
            if (i >= 0 && i < tabPositions.Length && point.X >= tabPositions[i] && point.X < tabPositions[i] + tabWidths[i])
            {
                tabIndex = i;
                return true;
            }
        }

        return true; // header band, over the overflow button or a gap between tabs
    }

    /// <summary>
    /// Gets or sets the height of the tab headers.
    /// </summary>
    public int TabHeight
    {
        get => _tabHeight;
        set
        {
            if (_tabHeight != value)
            {
                _tabHeight = value;
                MarkLayoutDirty();
                PerformLayout();
                Invalidate();
            }
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether the user can close the tab pages of this
    /// control through a close (X) glyph in each tab header. When <see langword="false"/>
    /// (the default), no close glyph is drawn, no horizontal space is reserved for it, and
    /// the close button is not hit-testable, so clicking a tab only selects it. When
    /// <see langword="true"/>, the glyph is rendered right-aligned in every tab and a click
    /// on it raises <see cref="TabCloseRequested"/>.
    /// </summary>
    [System.ComponentModel.Category("Appearance")]
    [System.ComponentModel.Description("Bestimmt, ob die Seiten über ein Schließen-Symbol schließbar sind.")]
    public bool TabsClosable
    {
        get => _tabsClosable;
        set
        {
            if (_tabsClosable != value)
            {
                _tabsClosable = value;
                _hoveredCloseTab = -1;
                Invalidate();
            }
        }
    }

    private (int[] positions, int[] widths, int visibleCount) CalculateTabLayout()
    {
        if (_tabPages.Count == 0)
        {
            _showOverflowButton = false;
            _firstVisibleTab = 0;
            _lastVisibleCount = 0;
            return (Array.Empty<int>(), Array.Empty<int>(), 0);
        }

        const int horizontalPadding = 16;
        const int minTabWidth = 40;
        float zoom = EffectiveZoom;
        int closeReserve = TabsClosable ? CloseButtonHitWidth : 0;

        var widths = new int[_tabPages.Count];
        int totalAllWidth = 0;
        for (int i = 0; i < _tabPages.Count; i++)
        {
            var text = _tabPages[i].Text;
            var measured = CoordinateTransform.MeasureText(text, EffectiveFont, zoom);
            var textLogicalWidth = measured.width / Math.Max(zoom, 0.001f);
            widths[i] = Math.Max((int)(textLogicalWidth + horizontalPadding + closeReserve), minTabWidth);
            totalAllWidth += widths[i];
        }

        var positions = new int[_tabPages.Count];
        int currentX = 0;

        if (totalAllWidth <= Width && _tabPages.Count > 0)
        {
            _showOverflowButton = false;
            _firstVisibleTab = 0;
            _lastVisibleCount = _tabPages.Count;
            for (int i = 0; i < _tabPages.Count; i++)
            {
                positions[i] = currentX;
                currentX += widths[i];
            }
            return (positions, widths, _tabPages.Count);
        }

        _showOverflowButton = true;
        int availableWidth = Width - OverflowButtonWidth;

        // Determine visible range that includes the selected tab
        // Start from selected tab and go backwards
        int lastVisible = _selectedIndex;
        int usedWidth = widths[_selectedIndex];
        int firstVisible = _selectedIndex;
        while (firstVisible > 0 && usedWidth + widths[firstVisible - 1] <= availableWidth)
        {
            firstVisible--;
            usedWidth += widths[firstVisible];
        }

        // Try to add tabs after the selected tab if space allows
        int rightEdge = usedWidth;
        for (int i = _selectedIndex + 1; i < _tabPages.Count; i++)
        {
            if (rightEdge + widths[i] <= availableWidth)
            {
                rightEdge += widths[i];
                lastVisible = i;
            }
            else
            {
                break;
            }
        }

        // Compute positions for visible range
        currentX = 0;
        for (int i = firstVisible; i <= lastVisible; i++)
        {
            positions[i] = currentX;
            currentX += widths[i];
        }

        int visibleCount = lastVisible - firstVisible + 1;
        _firstVisibleTab = firstVisible;
        _lastVisibleCount = visibleCount;
        return (positions, widths, visibleCount);
    }

    /// <summary>
    /// Gets the child control at the specified point, returning null for clicks in the tab header area.
    /// Adjusts the point by the tab header offset before checking bounds, since the TabPage
    /// is visually rendered below the header but its Bounds origin is at (0,0).
    /// </summary>
    /// <param name="point">The point to test, in TabControl coordinates.</param>
    /// <returns>The child control at the point, or null if in the header area.</returns>
    protected override Control? GetChildAtPoint(Point point)
    {
        var tabHeaderHeight = TabHeaderHeight;
        if (point.Y < tabHeaderHeight)
            return null;
        var adjusted = new Point(point.X, point.Y - tabHeaderHeight);
        if (SelectedTab != null && SelectedTab.HitTest(adjusted))
            return SelectedTab;
        return null;
    }

    /// <summary>
    /// Renders the tab control with its tab headers and selected page.
    /// </summary>
    /// <param name="g">The Graphics object to use for rendering.</param>
    public override void Render(Graphics g)
    {
        if (!Visible) return;

        var theme = ThemeManager.CurrentTheme;
        var font = EffectiveFont;
        var tabHeaderHeight = TabHeaderHeight;
        const int horizontalPadding = 16;

        var (tabPositions, tabWidths, visibleCount) = CalculateTabLayout();

        // Draw tab headers background
        g.FillRectangle(theme.TabHeaderBackground, 0, 0, Width, tabHeaderHeight);

        var tabTextColor = Enabled ? theme.TabSelectedText : theme.GrayText;
        var unselectedTabTextColor = Enabled ? theme.TabSelectedText : theme.GrayText;

        // Draw individual tabs with vertical separators
        for (int i = _firstVisibleTab; i < _firstVisibleTab + visibleCount; i++)
        {
            var x = tabPositions[i];
            var tabWidth = tabWidths[i];

            // Center the text on its measured line height so it sits on the same
            // optical line as the close glyph (font.Size alone underestimates the
            // rendered line height and would leave the text slightly below center)
            var textHeight = CoordinateTransform.MeasureText(_tabPages[i].Text, font, EffectiveZoom).height / Math.Max(EffectiveZoom, 0.001f);
            var textY = (tabHeaderHeight - textHeight) / 2f;

            if (i == _selectedIndex)
            {
                // Selected tab: white background, border on top/right/left (not bottom)
                g.FillRectangle(theme.TabSelectedBackground, x, 0, tabWidth, tabHeaderHeight);
                // Top border
                g.DrawLine(theme.TabSelectedBorder, x, 0, x + tabWidth, 0);
                // Left border
                g.DrawLine(theme.TabSelectedBorder, x, 0, x, tabHeaderHeight);
                // Right border
                g.DrawLine(theme.TabSelectedBorder, x + tabWidth, 0, x + tabWidth, tabHeaderHeight);
                g.DrawString(_tabPages[i].Text, font, tabTextColor, x + horizontalPadding / 2, textY);
            }
            else
            {
                // Unselected tabs: gray background
                g.FillRectangle(theme.TabUnselectedBackground, x, 0, tabWidth, tabHeaderHeight);
                g.DrawString(_tabPages[i].Text, font, unselectedTabTextColor, x + horizontalPadding / 2, textY);
            }

            // Draw the close (X) button, right-aligned within the tab (browser-style:
            // a plain dark-gray glyph without a circle base). Only when the tabs are
            // closable; otherwise no glyph is drawn and no space was reserved for it.
            if (TabsClosable)
            {
                var closeBounds = GetCloseButtonBounds(i, tabPositions, tabWidths);
                var glyphColor = i == _hoveredCloseTab ? theme.TabCloseGlyphHover : theme.TabCloseGlyph;
                if (i == _hoveredCloseTab)
                {
                    var hoverColor = Color.FromArgb(40, glyphColor.R, glyphColor.G, glyphColor.B);
                    var hoverX = closeBounds.X + (CloseButtonHitWidth - CloseHoverSize - CloseRightInset) / 2;
                    var hoverY = (tabHeaderHeight - CloseHoverSize) / 2;
                    g.FillEllipse(hoverColor, hoverX, hoverY, CloseHoverSize, CloseHoverSize);
                }

                var glyphCenterX = closeBounds.X + (CloseButtonHitWidth - CloseRightInset) / 2f;
                var glyphCenterY = tabHeaderHeight / 2f;
                g.DrawLine(glyphColor,
                    glyphCenterX - CloseGlyphArm, glyphCenterY - CloseGlyphArm,
                    glyphCenterX + CloseGlyphArm, glyphCenterY + CloseGlyphArm,
                    CloseGlyphThickness);
                g.DrawLine(glyphColor,
                    glyphCenterX - CloseGlyphArm, glyphCenterY + CloseGlyphArm,
                    glyphCenterX + CloseGlyphArm, glyphCenterY - CloseGlyphArm,
                    CloseGlyphThickness);
            }

            // Vertical separator between tabs (except after last tab)
            if (i < _firstVisibleTab + visibleCount - 1)
            {
                var sepX = x + tabWidth;
                g.DrawLine(theme.TabSeparator, sepX, 2, sepX, tabHeaderHeight - 2);
            }
        }

        // Draw overflow dropdown button
        if (_showOverflowButton)
        {
            var btnX = Width - OverflowButtonWidth;
            g.FillRectangle(theme.ControlBackground, btnX, 1, OverflowButtonWidth, tabHeaderHeight - 2);
            g.DrawLine(theme.ComboBoxDropdownButtonSeparator, btnX, 0, btnX, tabHeaderHeight);

            var cx = btnX + OverflowButtonWidth / 2;
            var cy = tabHeaderHeight / 2;
            var tw = 4;
            var th = 3;
            g.FillTriangle(theme.ComboBoxDropdownArrow,
                cx - tw, cy - th,
                cx + tw, cy - th,
                cx, cy + th);
        }

        // Draw separator line below tab headers (only for unselected area)
        if (visibleCount > 0 && _selectedIndex >= _firstVisibleTab && _selectedIndex < _firstVisibleTab + visibleCount)
        {
            var selectedTabX = tabPositions[_selectedIndex];
            var selectedTabWidth = tabWidths[_selectedIndex];

            if (_showOverflowButton)
            {
                var btnLeftEdge = Width - OverflowButtonWidth;
                // Line to the left of selected tab
                if (selectedTabX > 0)
                    g.DrawLine(theme.TabSeparator, 0, tabHeaderHeight, selectedTabX, tabHeaderHeight);
                // Line to the right of selected tab
                var rightStart = selectedTabX + selectedTabWidth;
                if (rightStart < btnLeftEdge)
                    g.DrawLine(theme.TabSeparator, rightStart, tabHeaderHeight, btnLeftEdge, tabHeaderHeight);
            }
            else
            {
                // Line to the left of selected tab
                if (selectedTabX > 0)
                    g.DrawLine(theme.TabSeparator, 0, tabHeaderHeight, selectedTabX, tabHeaderHeight);
                // Line to the right of selected tab
                var rightStart = selectedTabX + selectedTabWidth;
                if (rightStart < Width)
                    g.DrawLine(theme.TabSeparator, rightStart, tabHeaderHeight, Width, tabHeaderHeight);
            }
        }

        // Draw content area background (start at tabHeaderHeight to hide any child control borders at top)
        g.FillRectangle(theme.TabContentBackground, 0, tabHeaderHeight, Width, Height - tabHeaderHeight);

        // Render selected tab page content
        if (SelectedTab != null)
        {
            g.Save();
            g.TranslateTransform(0, tabHeaderHeight);
            SelectedTab.Render(g);
            g.Restore();
        }

        // Draw border around entire control (after content to ensure visibility)
        g.DrawRectangle(theme.ControlDark, 0, 0, Width, Height, 1);
    }

    /// <summary>
    /// Renders overlays (like dropdowns) with the same offset as Render to ensure
    /// child controls are positioned correctly.
    /// </summary>
    /// <param name="g">The Graphics object to use for rendering.</param>
    public override void RenderOverlay(Graphics g)
    {
        if (!Visible) return;

        var tabHeaderHeight = TabHeaderHeight;

        if (SelectedTab != null)
        {
            g.Save();
            g.TranslateTransform(0, tabHeaderHeight);
            SelectedTab.RenderOverlay(g);
            g.Restore();
        }

        if (!_overflowDroppedDown) return;

        var theme = ThemeManager.CurrentTheme;
        var font = EffectiveFont;
        var itemHeight = CoordinateTransform.GetItemHeight(font, EffectiveZoom);
        var overflowItems = GetOverflowTabs();
        var totalHeight = overflowItems.Count * itemHeight;
        var scrollBarWidth = ScrollBarEngine.DefaultScrollBarSize;
        var needsScrollbar = totalHeight > _overflowDropDownHeight;
        const int fullListWidth = OverflowButtonWidth + 150;
        var contentListWidth = needsScrollbar ? fullListWidth - scrollBarWidth : fullListWidth;
        var btnX = Width - OverflowButtonWidth;
        var dropX = btnX - (fullListWidth - OverflowButtonWidth);
        int dropY = tabHeaderHeight;

        g.FillRectangle(theme.MenuDropdownBackground, dropX, dropY, fullListWidth, _overflowDropDownHeight);
        g.DrawRectangle(theme.MenuDropdownBorder, dropX, dropY, fullListWidth, _overflowDropDownHeight, 1);

        _overflowScrollBar.SmallChange = itemHeight;
        _overflowScrollBar.ViewSize = _overflowDropDownHeight;
        _overflowScrollBar.ContentSize = totalHeight;
        if (needsScrollbar)
        {
            var scrollBarBounds = new Rectangle(dropX + contentListWidth, dropY, scrollBarWidth, _overflowDropDownHeight);
            _overflowScrollBar.Render(g, scrollBarBounds, theme);
        }

        _overflowScrollOffset = _overflowScrollBar.Value;

        g.SetClip(new Rectangle(dropX, dropY, contentListWidth, _overflowDropDownHeight));

        for (int i = 0; i < overflowItems.Count; i++)
        {
            var y = dropY + 2 + i * itemHeight - _overflowScrollOffset;

            if (y + itemHeight <= dropY) continue;
            if (y >= dropY + _overflowDropDownHeight) break;

            var actualIndex = _tabPages.IndexOf(overflowItems[i]);

            if (actualIndex == _selectedIndex)
            {
                g.FillRectangle(theme.Highlight, dropX + 1, y, contentListWidth - 2, itemHeight);
                g.DrawString(overflowItems[i].Text, font, theme.HighlightText, dropX + 4, y + 2);
            }
            else if (i == _overflowHoveredIndex)
            {
                g.FillRectangle(theme.HoverHighlight, dropX + 1, y, contentListWidth - 2, itemHeight);
                g.DrawString(overflowItems[i].Text, font, theme.ControlText, dropX + 4, y + 2);
            }
            else
            {
                g.DrawString(overflowItems[i].Text, font, theme.ControlText, dropX + 4, y + 2);
            }
        }

        g.ResetClip();
    }

    /// <summary>
    /// Tests hit test including the overflow dropdown area when open.
    /// </summary>
    public override bool HitTest(Point point)
    {
        if (Bounds.Contains(point))
            return true;

        if (_overflowDroppedDown)
        {
            const int fullListWidth = OverflowButtonWidth + 150;
            var btnX = Width - OverflowButtonWidth;
            var dropX = btnX - (fullListWidth - OverflowButtonWidth);
            var dropBounds = new Rectangle(X + dropX, Y + TabHeaderHeight, fullListWidth, _overflowDropDownHeight);
            if (dropBounds.Contains(point))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Gets the list of tab pages that are not in the visible tab header area.
    /// </summary>
    private List<TabPage> GetOverflowTabs()
    {
        if (!_showOverflowButton || _lastVisibleCount >= _tabPages.Count)
            return new List<TabPage>();

        var overflow = new List<TabPage>();
        for (int i = 0; i < _tabPages.Count; i++)
        {
            if (i < _firstVisibleTab || i >= _firstVisibleTab + _lastVisibleCount)
                overflow.Add(_tabPages[i]);
        }
        return overflow;
    }

    private void CloseOverflowDropdown()
    {
        _overflowDroppedDown = false;
        _overflowScrollOffset = 0;
        _overflowHoveredIndex = -1;
        _overflowScrollBar.ScrollTo(0);
        CapturingMouse = false;
        Invalidate();
    }

    /// <summary>
    /// Raises the MouseDown event to handle tab header clicks and overflow dropdown.
    /// </summary>
    /// <param name="e">The event arguments.</param>
    protected internal override void OnMouseDown(EventArgs e)
    {
        if (!Enabled) return;
        var args = e as MouseEventArgs;
        if (args == null) return;

        // Handle overflow dropdown item selection and button click
        var tabHeaderHeight = TabHeaderHeight;

        if (_overflowDroppedDown)
        {
            var itemHeight = CoordinateTransform.GetItemHeight(EffectiveFont, EffectiveZoom);
            var overflowItems = GetOverflowTabs();
            var totalHeight = overflowItems.Count * itemHeight;
            var scrollBarWidth = ScrollBarEngine.DefaultScrollBarSize;
            bool needsScrollbar = totalHeight > _overflowDropDownHeight;
            const int fullListWidth = OverflowButtonWidth + 150;
            var contentListWidth = needsScrollbar ? fullListWidth - scrollBarWidth : fullListWidth;
            var btnX = Width - OverflowButtonWidth;
            var dropX = btnX - (fullListWidth - OverflowButtonWidth);
            int dropY = tabHeaderHeight;

            if (args.X >= dropX && args.X < dropX + fullListWidth && args.Y >= dropY && args.Y < dropY + _overflowDropDownHeight)
            {
                if (needsScrollbar && args.X >= dropX + contentListWidth)
                {
                    var scrollBarBounds = new Rectangle(dropX + contentListWidth, dropY, scrollBarWidth, _overflowDropDownHeight);
                    _overflowScrollBar.HandleMouseDown(new Point(args.X, args.Y), scrollBarBounds, OverflowScrollBarCtx);
                    return;
                }

                int localY = args.Y - dropY - 2 + _overflowScrollOffset;
                if (localY >= 0)
                {
                    int index = localY / itemHeight;
                    if (index >= 0 && index < overflowItems.Count)
                    {
                        var actualIndex = _tabPages.IndexOf(overflowItems[index]);
                        if (actualIndex >= 0)
                            SelectedIndex = actualIndex;
                    }
                }

                CloseOverflowDropdown();
                return;
            }

            CloseOverflowDropdown();
            return;
        }

        // Handle overflow button click
        if (_showOverflowButton && args.Y < tabHeaderHeight && args.X >= Width - OverflowButtonWidth && args.X < Width)
        {
            _overflowDroppedDown = true;
            CapturingMouse = true;
            _overflowScrollOffset = 0;
            _overflowHoveredIndex = -1;
            Invalidate();
            return;
        }

        // Handle close button clicks before tab selection so the selection stays untouched
        if (TryHitCloseButton(new Point(args.X, args.Y), out int closeTabIndex) && closeTabIndex >= 0)
        {
            TabCloseRequested?.Invoke(this, _tabPages[closeTabIndex]);
            return;
        }

        // Handle tab header clicks
        if (TryHitTabHeaderArea(new Point(args.X, args.Y), out int tabIndex) && tabIndex >= 0)
        {
            SelectedIndex = tabIndex;
            return;
        }

        base.OnMouseDown(e);
    }

    /// <summary>
    /// Raises the MouseUp event. Handles scrollbar release in overflow dropdown.
    /// </summary>
    /// <param name="e">The event arguments.</param>
    protected internal override void OnMouseUp(EventArgs e)
    {
        if (_overflowScrollBar.IsDragging || _overflowScrollBar.IsUpButtonPressed || _overflowScrollBar.IsDownButtonPressed)
        {
            _overflowScrollBar.HandleMouseUp(OverflowScrollBarCtx);
            return;
        }

        if (!_overflowDroppedDown && CapturingMouse)
        {
            CapturingMouse = false;
            return;
        }
        base.OnMouseUp(e);
    }

    /// <summary>
    /// Raises the MouseMove event for hover tracking in overflow dropdown and scrollbar.
    /// </summary>
    /// <param name="e">The event arguments.</param>
    protected internal override void OnMouseMove(EventArgs e)
    {
        if (!Enabled) return;

        if (_overflowDroppedDown)
        {
            var args = e as MouseEventArgs;
            if (args != null)
            {
                var itemHeight = CoordinateTransform.GetItemHeight(EffectiveFont, EffectiveZoom);
                var overflowItems = GetOverflowTabs();
                var totalHeight = overflowItems.Count * itemHeight;
                var scrollBarWidth = ScrollBarEngine.DefaultScrollBarSize;
                const int fullListWidth = OverflowButtonWidth + 150;
                var contentListWidth = totalHeight > _overflowDropDownHeight ? fullListWidth - scrollBarWidth : fullListWidth;
                var btnX = Width - OverflowButtonWidth;
                var dropX = btnX - (fullListWidth - OverflowButtonWidth);
                int dropY = TabHeaderHeight;

                _overflowScrollBar.SmallChange = itemHeight;
                _overflowScrollBar.ViewSize = _overflowDropDownHeight;
                _overflowScrollBar.ContentSize = totalHeight;
                bool needsScrollbar = _overflowScrollBar.NeedsScrollbar;

                if (needsScrollbar)
                {
                    var scrollBarBounds = new Rectangle(dropX + contentListWidth, dropY, scrollBarWidth, _overflowDropDownHeight);
                    _overflowScrollBar.HandleMouseMove(new Point(args.X, args.Y), scrollBarBounds, OverflowScrollBarCtx);
                }

                if (args.Y >= dropY && args.Y < dropY + _overflowDropDownHeight)
                {
                    int localY = args.Y - dropY - 2 + _overflowScrollOffset;
                    if (localY >= 0)
                    {
                        int index = localY / itemHeight;
                        if (index >= 0 && index < overflowItems.Count)
                        {
                            if (_overflowHoveredIndex != index)
                            {
                                _overflowHoveredIndex = index;
                                Invalidate();
                            }
                        }
                        else if (_overflowHoveredIndex != -1)
                        {
                            _overflowHoveredIndex = -1;
                            Invalidate();
                        }
                    }
                    else if (_overflowHoveredIndex != -1)
                    {
                        _overflowHoveredIndex = -1;
                        Invalidate();
                    }
                }
                else if (_overflowHoveredIndex != -1)
                {
                    _overflowHoveredIndex = -1;
                    Invalidate();
                }
            }
            return;
        }

        // Track hover over the tab close buttons
        var moveArgs = e as MouseEventArgs;
        if (moveArgs != null)
        {
            var hovered = TryHitCloseButton(new Point(moveArgs.X, moveArgs.Y), out int closeIndex) ? closeIndex : -1;
            if (hovered != _hoveredCloseTab)
            {
                _hoveredCloseTab = hovered;
                Invalidate();
            }
        }

        base.OnMouseMove(e);
    }

    /// <summary>
    /// Raises the MouseLeave event and clears the close-button hover state.
    /// </summary>
    /// <param name="e">The event arguments.</param>
    protected override void OnMouseLeave(EventArgs e)
    {
        if (_hoveredCloseTab != -1)
        {
            _hoveredCloseTab = -1;
            Invalidate();
        }
        base.OnMouseLeave(e);
    }

    /// <summary>
    /// Raises the MouseWheel event for scrolling in the overflow dropdown.
    /// </summary>
    /// <param name="e">The event arguments.</param>
    protected internal override void OnMouseWheel(EventArgs e)
    {
        if (!Enabled) return;
        if (_overflowDroppedDown && !_overflowScrollBar.IsDragging)
        {
            var args = e as MouseEventArgs;
            if (args != null)
            {
                var itemHeight = CoordinateTransform.GetItemHeight(EffectiveFont, EffectiveZoom);
                var overflowItems = GetOverflowTabs();
                _overflowScrollBar.SmallChange = itemHeight;
                _overflowScrollBar.ViewSize = _overflowDropDownHeight;
                _overflowScrollBar.ContentSize = overflowItems.Count * itemHeight;
                if (_overflowScrollBar.NeedsScrollbar)
                    _overflowScrollBar.HandleMouseWheel(args.Delta, OverflowScrollBarCtx);
            }
            return;
        }
        base.OnMouseWheel(e);
    }

    /// <summary>
    /// Raises the KeyDown event and handles overflow dropdown keyboard navigation.
    /// </summary>
    /// <param name="e">A KeyEventArgs that contains the event data.</param>
    protected internal override void OnKeyDown(KeyEventArgs e)
    {
        if (!Enabled) return;

        var overflowItems = GetOverflowTabs();

        if (_overflowDroppedDown)
        {
            switch (e.KeyCode)
            {
                case Keys.Down:
                    if (_selectedIndex < _tabPages.Count - 1)
                    {
                        SelectedIndex++;
                        if (overflowItems.Count > 0)
                            EnsureOverflowSelectedVisible();
                    }
                    e.Handled = true;
                    break;
                case Keys.Up:
                    if (_selectedIndex > 0)
                    {
                        SelectedIndex--;
                        if (overflowItems.Count > 0)
                            EnsureOverflowSelectedVisible();
                    }
                    e.Handled = true;
                    break;
                case Keys.Enter:
                    CloseOverflowDropdown();
                    e.Handled = true;
                    break;
                case Keys.Escape:
                    CloseOverflowDropdown();
                    e.Handled = true;
                    break;
                default:
                    base.OnKeyDown(e);
                    break;
            }
            return;
        }

        switch (e.KeyCode)
        {
            case Keys.Left:
                if (_selectedIndex > 0)
                {
                    SelectedIndex--;
                    e.Handled = true;
                }
                break;
            case Keys.Right:
                if (_selectedIndex < _tabPages.Count - 1)
                {
                    SelectedIndex++;
                    e.Handled = true;
                }
                break;
            case Keys.F4:
                if (_showOverflowButton && overflowItems.Count > 0)
                {
                    _overflowDroppedDown = true;
                    CapturingMouse = true;
                    _overflowScrollOffset = 0;
                    _overflowHoveredIndex = -1;
                    EnsureOverflowSelectedVisible();
                    Invalidate();
                    e.Handled = true;
                }
                break;
            default:
                if (SelectedTab != null)
                {
                    var activeControl = SelectedTab.ActiveControl;
                    if (activeControl == null)
                    {
                        activeControl = GetFirstFocusableControl(SelectedTab);
                        if (activeControl != null)
                            SelectedTab.ActiveControl = activeControl;
                    }
                    if (activeControl != null)
                    {
                        activeControl.OnKeyDown(e);
                        if (e.Handled) return;
                    }
                }
                break;
        }
        base.OnKeyDown(e);
    }

    /// <summary>
    /// Gets the first focusable control within the specified container.
    /// Recursively searches child containers for the first control that can receive focus.
    /// </summary>
    /// <param name="container">The container to search in.</param>
    /// <returns>The first focusable control, or null if none found.</returns>
    private static Control? GetFirstFocusableControl(Control container)
    {
        foreach (Control child in container.Controls)
        {
            if (child.Visible && child.Enabled && child.TabStop)
                return child;
            if (child is ContainerControl subContainer)
            {
                var result = GetFirstFocusableControl(subContainer);
                if (result != null)
                    return result;
            }
        }
        return null;
    }

    private void EnsureOverflowSelectedVisible()
    {
        var overflowItems = GetOverflowTabs();
        if (overflowItems.Count == 0) return;

        var selInOverflow = overflowItems.FindIndex(t => _tabPages.IndexOf(t) == _selectedIndex);
        if (selInOverflow < 0) return;

        var itemHeight = CoordinateTransform.GetItemHeight(EffectiveFont, EffectiveZoom);
        int selTop = selInOverflow * itemHeight;
        int oldOffset = _overflowScrollOffset;
        _overflowScrollBar.ViewSize = _overflowDropDownHeight;
        _overflowScrollBar.ContentSize = overflowItems.Count * itemHeight;
        _overflowScrollBar.EnsureVisible(selTop, itemHeight);
        if (_overflowScrollBar.Value != oldOffset)
        {
            _overflowScrollOffset = _overflowScrollBar.Value;
            Invalidate();
        }
    }

    /// <summary>
    /// Raises the LostFocus event and closes the overflow dropdown.
    /// </summary>
    /// <param name="e">The event arguments.</param>
    protected internal override void OnLostFocus(EventArgs e)
    {
        if (_overflowDroppedDown)
            CloseOverflowDropdown();
        base.OnLostFocus(e);
    }

    /// <summary>
    /// Raises the KeyUp event and routes to the active control in the selected tab page.
    /// </summary>
    /// <param name="e">A KeyEventArgs that contains the event data.</param>
    protected internal override void OnKeyUp(KeyEventArgs e)
    {
        if (SelectedTab?.ActiveControl != null)
        {
            SelectedTab.ActiveControl.OnKeyUp(e);
            if (e.Handled) return;
        }
        base.OnKeyUp(e);
    }

    /// <summary>
    /// Raises the KeyPress event and routes to the active control in the selected tab page.
    /// </summary>
    /// <param name="e">A KeyPressEventArgs that contains the event data.</param>
    protected internal override void OnKeyPress(KeyPressEventArgs e)
    {
        if (SelectedTab?.ActiveControl != null)
        {
            SelectedTab.ActiveControl.OnKeyPress(e);
            if (e.Handled) return;
        }
        base.OnKeyPress(e);
    }

    /// <summary>
    /// Raises the TextInput event and routes to the active control in the selected tab page.
    /// </summary>
    /// <param name="text">The input text.</param>
    protected internal override void OnTextInput(string text)
    {
        if (SelectedTab?.ActiveControl != null)
        {
            SelectedTab.ActiveControl.OnTextInput(text);
        }
    }

    /// <summary>
    /// Raises the SelectedIndexChanged event.
    /// </summary>
    protected virtual void OnSelectedIndexChanged()
    {
        SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Occurs when the selected tab index changes.
    /// </summary>
    public event EventHandler? SelectedIndexChanged;

    private sealed class OverflowScrollBarContext : IScrollBarContext
    {
        private readonly TabControl _owner;
        public OverflowScrollBarContext(TabControl owner) => _owner = owner;
        public float Zoom => _owner.EffectiveZoom;
        public void Invalidate() => _owner.Invalidate();
        public void CaptureMouse(bool capture) => _owner.CapturingMouse = capture;
    }
}

/// <summary>
/// Represents a single tab page in a TabControl.
/// </summary>
public class TabPage : ContainerControl
{
    /// <summary>
    /// Initializes a new instance of TabPage.
    /// </summary>
    public TabPage()
    {
        Size = new Size(400, 250);
        _backColor = ThemeManager.CurrentTheme.TabContentBackground;
        TabStop = false;
    }

    /// <summary>
    /// Called when the theme changes. Updates tabpage-specific colors.
    /// </summary>
    /// <param name="newTheme">The new theme that was activated.</param>
    public override void OnThemeChanged(Theme newTheme)
    {
        if (!_backColorSet)
            _backColor = newTheme.TabContentBackground;
        if (!_foreColorSet)
            _foreColor = newTheme.ControlText;
        Invalidate();
    }

    private string _text = "Tab";

    /// <summary>
    /// Gets or sets the text of the tab page (displayed in the tab header).
    /// </summary>
    public new string Text
    {
        get => _text;
        set
        {
            if (_text != value)
            {
                _text = value;
                Invalidate();
            }
        }
    }

    /// <summary>
    /// Renders the tab page with its background.
    /// </summary>
    /// <param name="g">The Graphics object to use for rendering.</param>
    public override void Render(Graphics g)
    {
        if (!Visible) return;

        g.FillRectangle(BackColor, 0, 0, Width, Height);

        base.Render(g);
    }
}

/// <summary>
/// A status strip that displays information at the bottom of a form.
/// </summary>
[ToolboxIcon("OldSchoolForms.Ui.Resources.Icons.Controls.ctrl_statusstrip.svg")]
public class StatusStrip : ContainerControl
{
    private string _text = string.Empty;
    private readonly List<ToolStripStatusLabel> _items = new();

    /// <summary>
    /// Initializes a new instance of StatusStrip.
    /// </summary>
    public StatusStrip()
    {
        Size = new Size(400, 24);
        _backColor = ThemeManager.CurrentTheme.ControlBackground;
        Dock = DockStyle.Bottom;
    }

    /// <summary>
    /// Gets the collection of status labels displayed in the strip.
    /// </summary>
    [EditorButton("…")]
    public List<ToolStripStatusLabel> Items => _items;

    /// <summary>
    /// Hit-tests a point (in status strip coordinates) against the visible status labels.
    /// Used by the designer to select labels in situ.
    /// </summary>
    /// <param name="point">The point to test, in this control's local coordinates.</param>
    /// <returns>The status label under the point, or <see langword="null"/> if none.</returns>
    public ToolStripStatusLabel? HitTestItemPublic(Point point)
    {
        if (point.Y < 0 || point.Y > Height) return null;
        int x = 4;
        foreach (var label in _items)
        {
            if (!label.Visible) continue;
            int w = GetLabelWidth(label);
            if (point.X >= x && point.X < x + w) return label;
            x += w;
        }
        return null;
    }

    /// <summary>
    /// Gets the bounding rectangle of a status label in this control's local coordinates.
    /// Used by the designer to draw the selection highlight.
    /// </summary>
    /// <param name="label">The status label to measure.</param>
    /// <returns>The label bounds, or <see cref="Rectangle.Empty"/> if the label is not present.</returns>
    public Rectangle GetItemBoundsPublic(ToolStripStatusLabel label)
    {
        int index = _items.IndexOf(label);
        if (index < 0) return Rectangle.Empty;
        int x = GetLabelX(index);
        int w = GetLabelWidth(label);
        return new Rectangle(x, 0, w, Height);
    }

    /// <summary>
    /// Gets the bounds of the designer "add item" button that appears after the last status label.
    /// </summary>
    /// <returns>The add-button bounds in this control's local coordinates.</returns>
    public Rectangle GetAddItemButtonBoundsPublic()
    {
        int x = GetLabelX(_items.Count) + 2;
        return new Rectangle(x, 2, 18, Math.Max(4, Height - 4));
    }

    private Font GetLabelFont(ToolStripStatusLabel label) => label.Font ?? EffectiveFont;

    private int GetLabelWidth(ToolStripStatusLabel label)
    {
        var font = GetLabelFont(label);
        float zoom = EffectiveZoom;
        float scaledFontSize = font.Size * zoom;
        return label.Text.Length * (int)(scaledFontSize / 2) + 8;
    }

    private int GetLabelX(int index)
    {
        int x = 4;
        for (int i = 0; i < index && i < _items.Count; i++)
        {
            if (_items[i].Visible)
                x += GetLabelWidth(_items[i]);
        }
        return x;
    }

    /// <summary>
    /// Called when the theme changes. Updates statusstrip-specific colors.
    /// </summary>
    /// <param name="newTheme">The new theme that was activated.</param>
    public override void OnThemeChanged(Theme newTheme)
    {
        if (!_backColorSet)
            _backColor = newTheme.ControlBackground;
        if (!_foreColorSet)
            _foreColor = newTheme.ControlText;
        Invalidate();
    }

    /// <summary>
    /// Renders the StatusStrip with its background and top border line.
    /// </summary>
    /// <param name="g">The Graphics object to use for rendering.</param>
    public override void Render(Graphics g)
    {
        if (!Visible) return;

        var theme = ThemeManager.CurrentTheme;

        g.FillRectangle(BackColor, 0, 0, Width, Height);
        g.DrawLine(theme.StatusStripTopLine, 0, 0, Width, 0, 1);

        int x = 4;
        foreach (var label in _items)
        {
            if (!label.Visible) continue;
            var labelFont = GetLabelFont(label);
            int w = GetLabelWidth(label);
            int textY = (int)CoordinateTransform.CenterVertically(Height, labelFont, EffectiveZoom);
            g.DrawString(label.Text, labelFont, label.ForeColor, x + 4, textY);
            x += w;
        }

        base.Render(g);
    }
}

/// <summary>
/// Represents a label in a StatusStrip.
/// </summary>
public class ToolStripStatusLabel : Component
{
    private string _text = string.Empty;
    private Color _foreColor = ThemeManager.CurrentTheme.ControlText;
    private Font? _font;
    private bool _visible = true;

    /// <summary>
    /// Gets or sets the text of the status label.
    /// </summary>
    public string Text
    {
        get => _text;
        set => _text = value;
    }

    /// <summary>
    /// Gets or sets whether the status label is shown in the strip.
    /// </summary>
    public bool Visible
    {
        get => _visible;
        set => _visible = value;
    }

    /// <summary>
    /// Gets or sets the foreground color of the status label.
    /// </summary>
    public Color ForeColor
    {
        get => _foreColor;
        set => _foreColor = value;
    }

    /// <summary>
    /// Gets or sets the font of the status label.
    /// </summary>
    public Font? Font
    {
        get => _font;
        set => _font = value;
    }
}