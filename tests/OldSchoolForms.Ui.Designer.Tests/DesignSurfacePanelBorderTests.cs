using System.Linq;
using OldSchoolForms.Ui.Controls.Basic;
using OldSchoolForms.Ui.Controls.Containers;
using OldSchoolForms.Ui.Core;
using OldSchoolForms.Ui.Layout;
using OldSchoolForms.Ui.Rendering;
using Xunit;

namespace OldSchoolForms.Ui.Designer.Tests;

/// <summary>
/// Verifies that the design surface draws a fine dashed outline around unselected
/// panel-type controls that paint no natural border, so they remain visible even
/// when their background color matches the form's background.
/// </summary>
public class DesignSurfacePanelBorderTests
{
    private const float Tolerance = 0.5f;

    private static int DashedEdgeCount(Graphics g, Control control)
    {
        var origin = control.PointToScreen(Point.Empty);
        int left = origin.X, top = origin.Y, right = origin.X + control.Width, bottom = origin.Y + control.Height;
        return g.GetCommands().Count(c =>
            c.Type == DrawCommandType.DrawLine &&
            c.DashPattern != null &&
            ((IsHorizontal(c) && Math.Abs(c.Y - top) < Tolerance && Math.Abs(Math.Abs(c.X2 - c.X) - control.Width) < Tolerance) ||
             (IsHorizontal(c) && Math.Abs(c.Y - bottom) < Tolerance && Math.Abs(Math.Abs(c.X2 - c.X) - control.Width) < Tolerance) ||
             (IsVertical(c) && Math.Abs(c.X - left) < Tolerance && Math.Abs(Math.Abs(c.Y2 - c.Y) - control.Height) < Tolerance) ||
             (IsVertical(c) && Math.Abs(c.X - right) < Tolerance && Math.Abs(Math.Abs(c.Y2 - c.Y) - control.Height) < Tolerance)));
    }

    private static bool IsHorizontal(DrawCommand c) => Math.Abs(c.Y2 - c.Y) < Tolerance;
    private static bool IsVertical(DrawCommand c) => Math.Abs(c.X2 - c.X) < Tolerance;

    [Fact]
    public void UnselectedBorderlessPanel_GetsDashedOutline()
    {
        var surface = new DesignSurface { SnapToGrid = false, Size = new Size(400, 400) };
        var panel = new Panel { BorderStyle = BorderStyle.None };
        surface.AddControl(panel, new Point(64, 48));
        surface.Selection.DeselectAll();

        using var g = new Graphics();
        surface.Render(g);

        Assert.Equal(4, DashedEdgeCount(g, panel));
    }

    [Fact]
    public void SelectedPanel_GetsNoDashedOutline()
    {
        var surface = new DesignSurface { SnapToGrid = false, Size = new Size(400, 400) };
        var panel = new Panel { BorderStyle = BorderStyle.None };
        surface.AddControl(panel, new Point(64, 48));

        Assert.True(surface.Selection.PrimarySelection != null);

        using var g = new Graphics();
        surface.Render(g);

        Assert.Equal(0, DashedEdgeCount(g, panel));
    }

    [Fact]
    public void PanelWithFixedSingleBorder_GetsNoDashedOutline()
    {
        var surface = new DesignSurface { SnapToGrid = false, Size = new Size(400, 400) };
        var panel = new Panel { BorderStyle = BorderStyle.FixedSingle };
        surface.AddControl(panel, new Point(64, 48));
        surface.Selection.DeselectAll();

        using var g = new Graphics();
        surface.Render(g);

        Assert.Equal(0, DashedEdgeCount(g, panel));
    }

    [Fact]
    public void UnselectedSplitPanel_GetsDashedOutline()
    {
        var surface = new DesignSurface { SnapToGrid = false, Size = new Size(400, 400) };
        var split = new SplitPanel();
        surface.AddControl(split, new Point(32, 32));
        surface.Selection.DeselectAll();

        using var g = new Graphics();
        surface.Render(g);

        Assert.Equal(4, DashedEdgeCount(g, split));
    }

    [Fact]
    public void UnselectedFlowLayoutPanel_GetsDashedOutline()
    {
        var surface = new DesignSurface { SnapToGrid = false, Size = new Size(400, 400) };
        var flow = new FlowLayoutPanel();
        surface.AddControl(flow, new Point(32, 32));
        surface.Selection.DeselectAll();

        using var g = new Graphics();
        surface.Render(g);

        Assert.Equal(4, DashedEdgeCount(g, flow));
    }

    [Fact]
    public void UnselectedTableLayoutPanel_GetsDashedOutline()
    {
        var surface = new DesignSurface { SnapToGrid = false, Size = new Size(400, 400) };
        var table = new TableLayoutPanel();
        surface.AddControl(table, new Point(32, 32));
        surface.Selection.DeselectAll();

        using var g = new Graphics();
        surface.Render(g);

        Assert.Equal(4, DashedEdgeCount(g, table));
    }

    [Fact]
    public void UnselectedNonPanelControl_GetsNoDashedOutline()
    {
        var surface = new DesignSurface { SnapToGrid = false, Size = new Size(400, 400) };
        var button = new Button();
        surface.AddControl(button, new Point(32, 32));
        surface.Selection.DeselectAll();

        using var g = new Graphics();
        surface.Render(g);

        Assert.Equal(0, DashedEdgeCount(g, button));
    }

    [Fact]
    public void NestedUnselectedPanelInsideSelectedPanel_GetsDashedOutline()
    {
        var surface = new DesignSurface { SnapToGrid = false, Size = new Size(400, 400) };
        var outer = new Panel { BorderStyle = BorderStyle.None, Size = new Size(300, 250) };
        surface.AddControl(outer, new Point(16, 16));

        var inner = new Panel { BorderStyle = BorderStyle.None, Size = new Size(120, 90) };
        surface.AddControl(inner, outer, new Point(24, 24));
        surface.Selection.DeselectAll();

        using var g = new Graphics();
        surface.Render(g);

        Assert.Equal(4, DashedEdgeCount(g, inner));
    }
}
