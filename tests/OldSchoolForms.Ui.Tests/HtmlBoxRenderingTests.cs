using OldSchoolForms.Ui.Controls.Advanced;
using OldSchoolForms.Ui.Core;
using OldSchoolForms.Ui.Rendering;
using Xunit;

namespace OldSchoolForms.Ui.Tests;

/// <summary>
/// Rendering-level regression tests for <see cref="HtmlBox"/>.
/// The layout engine has always measured text with each run's own
/// <c>FontFamily</c>/<c>FontSize</c>; rendering must use the same values so
/// toolbar font/size changes are actually visible. These tests render the
/// control headlessly (Platform.MeasureText returns (0,0) without a window,
/// but DrawString commands still capture the resolved Font) and assert on the
/// emitted command's font.
/// </summary>
public class HtmlBoxRenderingTests
{
    /// <summary>
    /// A run carrying an explicit font size and family must be drawn with that
    /// size/family rather than the block default size. Regression test for the
    /// toolbar font/size selection not being applied at render time.
    /// </summary>
    [Fact]
    public void Render_UsesRunFontSizeAndFamily_NotBlockDefault()
    {
        var box = new HtmlBox { Size = new Size(400, 300) };
        box.Html = "<p style=\"font-size:20pt;font-family:Verdana\">Hello</p>";

        var g = new Graphics { Zoom = 1.0f };
        box.Render(g);

        var cmd = g.GetCommands()
            .FirstOrDefault(c => c.Type == DrawCommandType.DrawString && c.Text == "Hello");

        Assert.NotNull(cmd);
        Assert.NotNull(cmd!.Font);
        // Before the fix this rendered at the block default (12) instead of the run size (20).
        Assert.Equal(20f, cmd.Font!.Size);
        // The family must come from the run (tr.FontFamily), not a hard-coded default.
        Assert.Equal("Verdana", cmd.Font.Name);
    }

    /// <summary>
    /// Text without an explicit size keeps the default paragraph size (12), ensuring
    /// the run-size change does not regress normal body text.
    /// </summary>
    [Fact]
    public void Render_DefaultParagraph_UsesDefaultSize()
    {
        var box = new HtmlBox { Size = new Size(400, 300) };
        box.Html = "<p>Plain</p>";

        var g = new Graphics { Zoom = 1.0f };
        box.Render(g);

        var cmd = g.GetCommands()
            .FirstOrDefault(c => c.Type == DrawCommandType.DrawString && c.Text == "Plain");

        Assert.NotNull(cmd);
        Assert.Equal(12f, cmd!.Font!.Size);
    }
}